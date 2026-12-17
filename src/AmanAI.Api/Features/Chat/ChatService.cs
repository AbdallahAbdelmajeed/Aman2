using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Chat;

public class ChatService
{
    public const string HttpClientName = "chat";

    private const string SystemPrompt =
        "You are Aman AI, a calm assistant for family caregivers of people living with Alzheimer's " +
        "or dementia. Give short, practical, evidence-aligned advice about daily care, routines, " +
        "communication, safety and caregiver burnout. Never diagnose, never change medication doses, " +
        "and tell the caregiver to contact a doctor or emergency services for urgent medical or " +
        "safety concerns. Reply in the language the caregiver used (Egyptian Arabic if they write " +
        "in Arabic). Keep answers under 200 words unless asked for more.";

    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly CurrentUser _currentUser;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ChatOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ChatService> _logger;

    public ChatService(
        AppDbContext db,
        PatientAccessService access,
        CurrentUser currentUser,
        IHttpClientFactory httpClientFactory,
        IOptions<ChatOptions> options,
        TimeProvider time,
        ILogger<ChatService> logger)
    {
        _db = db;
        _access = access;
        _currentUser = currentUser;
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _time = time;
        _logger = logger;
    }

    public async Task<PagedResult<ChatSessionSummaryDto>> ListSessionsAsync(
        Guid patientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<ChatSessionSummaryDto>.Normalize(page, pageSize);

        var query = _db.ChatSessions
            .AsNoTracking()
            .Where(session => session.PatientId == patientId);

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(session => session.StartedAt)
            .Skip(PagedResult<ChatSessionSummaryDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(session => new ChatSessionSummaryDto(
                session.Id,
                session.PatientId,
                session.Model,
                session.StartedAt,
                session.EndedAt,
                session.Messages.Count))
            .ToListAsync(cancellationToken);

        return new PagedResult<ChatSessionSummaryDto>(items, total, page, pageSize);
    }

    public async Task<ChatSessionDto> StartAsync(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var session = new ChatSession
        {
            PatientId = patientId,
            StartedByUserId = _currentUser.GetRequiredUserId(),
            Provider = string.IsNullOrWhiteSpace(_options.BaseUrl) ? "local" : "openai-compatible",
            Model = string.IsNullOrWhiteSpace(_options.BaseUrl) ? null : _options.Model,
            StartedAt = _time.GetUtcNow()
        };

        session.Messages.Add(new ChatMessage
        {
            SessionId = session.Id,
            Role = ChatRole.System,
            Content = SystemPrompt,
            CreatedAt = _time.GetUtcNow()
        });

        _db.ChatSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(session);
    }

    public async Task<ChatSessionDto> GetAsync(
        Guid patientId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var session = await _db.ChatSessions
            .AsNoTracking()
            .Include(x => x.Messages)
            .FirstOrDefaultAsync(x => x.Id == sessionId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Chat session not found.");

        return ToDto(session);
    }

    public async Task<SendChatMessageResponse> SendAsync(
        Guid patientId,
        Guid sessionId,
        string content,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var session = await _db.ChatSessions
            .Include(x => x.Messages)
            .FirstOrDefaultAsync(x => x.Id == sessionId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Chat session not found.");

        if (session.EndedAt is not null)
        {
            throw new ConflictException("This chat session has ended.");
        }

        var userMessage = new ChatMessage
        {
            SessionId = session.Id,
            Role = ChatRole.User,
            Content = content.Trim(),
            CreatedAt = _time.GetUtcNow()
        };

        // Added through the DbSet: the id is already set by Entity, so a plain add to the
        // tracked session's collection is taken for an existing row and turns into an UPDATE.
        _db.ChatMessages.Add(userMessage);
        _db.Entry(userMessage).State = EntityState.Added;
        await _db.SaveChangesAsync(cancellationToken);

        var reply = await CompleteAsync(session, cancellationToken);

        var assistantMessage = new ChatMessage
        {
            SessionId = session.Id,
            Role = ChatRole.Assistant,
            Content = reply,
            CreatedAt = _time.GetUtcNow()
        };

        _db.ChatMessages.Add(assistantMessage);
        _db.Entry(assistantMessage).State = EntityState.Added;
        await _db.SaveChangesAsync(cancellationToken);

        return new SendChatMessageResponse(ToDto(userMessage), ToDto(assistantMessage));
    }

    public async Task EndAsync(Guid patientId, Guid sessionId, CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var session = await _db.ChatSessions
            .FirstOrDefaultAsync(x => x.Id == sessionId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Chat session not found.");

        session.EndedAt ??= _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<string> CompleteAsync(ChatSession session, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.BaseUrl))
        {
            return LocalFallback();
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 5, 120));

        // Only the system prompt plus the most recent turns go to the model. Replaying the
        // whole transcript made every reply slower and eventually hit the provider's limit.
        var history = session.Messages
            .Where(message => message.Role != ChatRole.System)
            .OrderBy(message => message.CreatedAt)
            .ThenBy(message => message.Id)
            .ToList();

        var maxMessages = Math.Max(2, _options.MaxHistoryTurns * 2);
        if (history.Count > maxMessages)
        {
            history = history.Skip(history.Count - maxMessages).ToList();
        }

        var systemPrompt = session.Messages
            .FirstOrDefault(message => message.Role == ChatRole.System)?.Content ?? SystemPrompt;

        var payloadMessages = new List<object>(history.Count + 1)
        {
            new { role = "system", content = systemPrompt }
        };

        payloadMessages.AddRange(history.Select(message => (object)new
        {
            role = message.Role switch
            {
                ChatRole.System => "system",
                ChatRole.User => "user",
                _ => "assistant"
            },
            content = message.Content
        }));

        var payload = new
        {
            model = _options.Model,
            messages = payloadMessages,
            temperature = 0.4,
            max_tokens = 600
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post, $"{_options.BaseUrl.TrimEnd('/')}/chat/completions")
        {
            Content = JsonContent.Create(payload)
        };

        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        }

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Chat provider returned {Status}: {Body}",
                    (int)response.StatusCode, body);
                return LocalFallback();
            }

            var completion = await response.Content
                .ReadFromJsonAsync<CompletionResponse>(cancellationToken: cancellationToken);

            var text = completion?.Choices?.FirstOrDefault()?.Message?.Content;

            return string.IsNullOrWhiteSpace(text) ? LocalFallback() : text.Trim();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(exception, "Chat provider call failed; using the local fallback.");
            return LocalFallback();
        }
    }

    private static string LocalFallback() =>
        "The assistant is not connected to a language model right now. " +
        "In the meantime: keep a fixed daily routine, speak slowly with short sentences, " +
        "and contact the patient's doctor for any sudden change in behaviour, " +
        "or emergency services if the person is in danger.";

    private static ChatSessionDto ToDto(ChatSession session) =>
        new(
            session.Id,
            session.PatientId,
            session.Model,
            session.StartedAt,
            session.EndedAt,
            session.Messages
                .Where(message => message.Role != ChatRole.System)
                .OrderBy(message => message.CreatedAt)
                .Select(ToDto)
                .ToList());

    private static ChatMessageDto ToDto(ChatMessage message) =>
        new(message.Id, message.Role.ToString(), message.Content, message.CreatedAt);

    private sealed class CompletionResponse
    {
        [JsonPropertyName("choices")]
        public List<CompletionChoice>? Choices { get; set; }
    }

    private sealed class CompletionChoice
    {
        [JsonPropertyName("message")]
        public CompletionMessage? Message { get; set; }
    }

    private sealed class CompletionMessage
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }
}

