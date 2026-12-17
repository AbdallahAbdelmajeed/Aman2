using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Chat;

public class SendChatMessageRequestValidator : AbstractValidator<SendChatMessageRequest>
{
    public SendChatMessageRequestValidator()
    {
        RuleFor(x => x.Content).NotEmpty().MaximumLength(4000);
    }
}

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[EnableRateLimiting("chat")]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/chat/sessions")]
[Produces("application/json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class ChatController : ControllerBase
{
    private readonly ChatService _chatService;

    public ChatController(ChatService chatService)
    {
        _chatService = chatService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<ChatSessionSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<ChatSessionSummaryDto>>> List(
        Guid patientId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<ChatSessionSummaryDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var sessions = await _chatService.ListSessionsAsync(
            patientId, page, pageSize, cancellationToken);
        return Ok(sessions);
    }

    [HttpPost]
    [ProducesResponseType(typeof(ChatSessionDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<ChatSessionDto>> Start(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        var session = await _chatService.StartAsync(patientId, cancellationToken);
        return CreatedAtAction(
            nameof(Get),
            new { patientId, sessionId = session.Id, version = "1" },
            session);
    }

    [HttpGet("{sessionId:guid}")]
    [ProducesResponseType(typeof(ChatSessionDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ChatSessionDto>> Get(
        Guid patientId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await _chatService.GetAsync(patientId, sessionId, cancellationToken);
        return Ok(session);
    }

    [HttpPost("{sessionId:guid}/messages")]
    [ProducesResponseType(typeof(SendChatMessageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SendChatMessageResponse>> Send(
        Guid patientId,
        Guid sessionId,
        [FromBody] SendChatMessageRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _chatService.SendAsync(
            patientId, sessionId, request.Content, cancellationToken);
        return Ok(response);
    }

    [HttpPost("{sessionId:guid}/end")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> End(
        Guid patientId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await _chatService.EndAsync(patientId, sessionId, cancellationToken);
        return NoContent();
    }
}
