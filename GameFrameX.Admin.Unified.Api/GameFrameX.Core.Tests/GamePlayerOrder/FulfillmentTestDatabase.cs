using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using SqlSugar;

namespace GameFrameX.Core.Tests.GamePlayerOrder;

internal static class FulfillmentTestDatabase
{
    /// <summary>SqlSugarScope 按异步上下文持有连接，并发请求不能继承父请求的读取器或事务。</summary>
    public static Task<T> SeparateRequestAsync<T>(Func<Task<T>> action)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(action);
        }
    }

    public static (SqlSugarScope Db, IDisposable Ownership) Create()
    {
        if (PostgresTestDatabase.TryCreate(out var postgres, out var unavailable, "gfx_fulfillment"))
        {
            var config = postgres!.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            var db = new SqlSugarScope(config);
            return (db, postgres);
        }

        throw new InvalidOperationException("PostgreSQL 测试库不可用：" + unavailable);
    }
}
