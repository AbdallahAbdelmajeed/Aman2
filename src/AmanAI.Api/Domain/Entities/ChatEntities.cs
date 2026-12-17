using AmanAI.Api.Domain.Enums;

namespace AmanAI.Api.Domain.Entities;

public class ChatSession : Entity
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public Guid StartedByUserId { get; set; }
    public string Provider { get; set; } = "default";
    public string? Model { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }

    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
}

public class ChatMessage : Entity
{
    public Guid SessionId { get; set; }
    public ChatSession Session { get; set; } = null!;

    public ChatRole Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public int? TokensIn { get; set; }
    public int? TokensOut { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
