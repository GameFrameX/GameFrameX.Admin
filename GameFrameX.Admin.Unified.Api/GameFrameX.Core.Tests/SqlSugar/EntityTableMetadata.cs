using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>一次性读取生产映射，断言使用独立的物理表名预期。</summary>
internal static class EntityTableMetadata
{
    internal static IReadOnlyDictionary<Type, string> Names { get; } = ReadNames();

    private static IReadOnlyDictionary<Type, string> ReadNames()
    {
        var configuration = new ConnectionConfig
        {
            DbType = DbType.PostgreSQL,
            ConnectionString = Environment.GetEnvironmentVariable(PostgresTestDatabase.ConnectionStringEnvironmentVariable)
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(configuration);
        using (var database = new SqlSugarClient(configuration))
        {
            return typeof(SystemUserEntity).Assembly.GetTypes()
                .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsDefined(typeof(SugarTable), false))
                .ToDictionary(type => type, type => database.EntityMaintenance.GetEntityInfo(type).DbTableName);
        }
    }
}
