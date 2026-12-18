#nullable enable
using Microsoft.Data.Sqlite;
using SihyuPOSPayroll.Data;
using SihyuPOSPayroll.Models;

namespace SihyuPOSPayroll.Services;

/// <summary>Persists AI conversations separately for each logged-in user.</summary>
public sealed class AiChatHistoryService
{
    public AiChatHistoryService()
    {
        EnsureSchema();
    }

    public List<AiChatHistoryEntry> GetForUser(int userId)
    {
        if (userId <= 0) return new List<AiChatHistoryEntry>();

        var result = new List<AiChatHistoryEntry>();
        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, user_id, is_user_message, message, created_at
            FROM ai_chat_history
            WHERE user_id = @userId
            ORDER BY id ASC;";
        cmd.Parameters.AddWithValue("@userId", userId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            DateTime.TryParse(reader.GetString(4), out var createdAt);
            result.Add(new AiChatHistoryEntry
            {
                Id = reader.GetInt64(0),
                UserId = reader.GetInt32(1),
                IsUserMessage = reader.GetInt32(2) != 0,
                Message = reader.GetString(3),
                CreatedAt = createdAt
            });
        }
        return result;
    }

    public void Add(int userId, bool isUserMessage, string message)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(message)) return;

        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO ai_chat_history (user_id, is_user_message, message, created_at)
            VALUES (@userId, @isUser, @message, datetime('now'));";
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@isUser", isUserMessage ? 1 : 0);
        cmd.Parameters.AddWithValue("@message", message);
        cmd.ExecuteNonQuery();
    }

    public void ClearForUser(int userId)
    {
        if (userId <= 0) return;

        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM ai_chat_history WHERE user_id = @userId;";
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.ExecuteNonQuery();
    }

    private static void EnsureSchema()
    {
        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS ai_chat_history (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id         INTEGER NOT NULL,
                is_user_message INTEGER NOT NULL DEFAULT 0,
                message         TEXT NOT NULL,
                created_at      TEXT NOT NULL DEFAULT (datetime('now'))
            );
            CREATE INDEX IF NOT EXISTS idx_ai_chat_history_user
                ON ai_chat_history(user_id, id);";
        cmd.ExecuteNonQuery();
    }
}
