namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

public static class GamePlayerOrderStorage
{
    public static bool IsUniqueViolation(Exception exception)
    {
        var root = exception.GetBaseException();
        return root is Npgsql.PostgresException { SqlState: "23505" }
               || root is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 };
    }
}
