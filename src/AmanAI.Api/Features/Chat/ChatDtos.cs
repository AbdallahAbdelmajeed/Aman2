namespace AmanAI.Api.Features.Chat;

public record ChatMessageDto(
    Guid Id,
    string Role,
    string Content,
    DateTimeOffset CreatedAt);

public record ChatSessionDto(
    Guid Id,
    Guid PatientId,
    string? Model,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<ChatMessageDto> Messages);

public record ChatSessionSummaryDto(
    Guid Id,
    Guid PatientId,
    string? Model,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int MessageCount);

public record StartChatRequest(Guid PatientId);

public record SendChatMessageRequest(string Content);

public record SendChatMessageResponse(
    ChatMessageDto UserMessage,
    ChatMessageDto AssistantMessage);
