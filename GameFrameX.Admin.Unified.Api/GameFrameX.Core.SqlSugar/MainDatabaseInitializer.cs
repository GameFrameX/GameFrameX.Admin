using System.Data;
using GameFrameX.Entity.Business;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 主库启动初始化：按实体 CodeFirst 建表，可重复执行；Web / Client / Hub 三宿主共用。
/// 多实例同时启动时不使用任何数据库锁：各宿主在同一事务内执行幂等的建表，与并发初始化冲突时回滚后重试。
/// </summary>
public static class MainDatabaseInitializer
{
    /// <summary>与并发初始化冲突时的最多尝试次数（含首次）。</summary>
    private const int MaxAttempts = 3;

    /// <summary>PostgreSQL 并发建表或建索引时暴露的瞬时冲突 SQLSTATE：序列化失败、死锁、同名表/列/对象已存在、唯一冲突。</summary>
    private static readonly HashSet<string> ConcurrentStates = new(StringComparer.Ordinal) { "40001", "40P01", "42P07", "42701", "42710", "23505" };

    /// <summary>按实体建表并落成约束；整体在一个事务内完成，失败全部回滚。与另一宿主的并发初始化冲突时等待后重试。</summary>
    /// <param name="config">主库连接配置。PostgreSQL 数据库须已存在。</param>
    public static void EnsureReady(ConnectionConfig config)
    {
        for (var attempt = 1;; attempt++)
        {
            try
            {
                using (var db = OpenMaintenanceConnection(config))
                {
                    db.Ado.BeginTran(IsolationLevel.Serializable);
                    try
                    {
                        foreach (var type in typeof(ApplicationEntity).Assembly.GetTypes()
                                     .Where(type => type.IsClass && !type.IsAbstract && type.IsDefined(typeof(SugarTable), false)))
                        {
                            db.CodeFirst.InitTables(type);
                        }

                        db.Ado.CommitTran();
                    }
                    catch
                    {
                        db.Ado.RollbackTran();
                        throw;
                    }
                }

                return;
            }
            catch (Exception exception) when (attempt < MaxAttempts && IsConcurrentInitializationConflict(exception))
            {
                // 另一宿主正在同时初始化：待其提交后，本轮幂等安装只会看到已就绪的状态。
                Thread.Sleep(attempt * 200);
            }
        }
    }

    /// <summary>另一宿主并发初始化时暴露的瞬时冲突：PostgreSQL 的序列化失败、死锁、同名对象已存在与唯一冲突。</summary>
    private static bool IsConcurrentInitializationConflict(Exception exception)
    {
        for (var current = exception; current != null; current = current.InnerException!)
        {
            if (current is Npgsql.PostgresException { SqlState: var state } && ConcurrentStates.Contains(state))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>创建不带业务过滤器与审计回调的独占维护连接，连接由调用方释放。</summary>
    public static SqlSugarClient OpenMaintenanceConnection(ConnectionConfig source)
    {
        var config = new ConnectionConfig { ConfigId = "main", DbType = source.DbType, ConnectionString = source.ConnectionString };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        config.IsAutoCloseConnection = false;
        var db = new SqlSugarClient(config);
        db.Ado.Open();
        return db;
    }
}
