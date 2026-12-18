#nullable enable

namespace SihyuPOSPayroll.Models;

public sealed class AiChatHistoryEntry
{
    public long Id { get; init; }
    public int UserId { get; init; }
    public bool IsUserMessage { get; init; }
    public string Message { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}
