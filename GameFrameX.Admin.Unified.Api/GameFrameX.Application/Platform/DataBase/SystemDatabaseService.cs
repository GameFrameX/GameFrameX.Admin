using GameFrameX.Core.Authorization;
using GameFrameX.Entity.Routing;
using System.Reflection.Emit;
using GameFrameX.Application.Platform.DataBase.Dto;
using GameFrameX.Core.Extension.Const;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using Microsoft.Extensions.Configuration;

namespace GameFrameX.Application.Platform.DataBase;

/// <summary>
/// 系统数据库管理服务
/// </summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 250)]
public class SystemDatabaseService : IAdminApiController
{
    private readonly ISqlSugarClient _db;
    private readonly IConfiguration _configuration;

    public SystemDatabaseService(ISqlSugarClient db,
        IConfiguration configuration)
    {
        _db = db;
        _configuration = configuration;
    }

    /// <summary>
    /// 主库连接直接来自 DbConnection 配置节（扁平键；ConfigId 缺省按 main 归一）。
    /// </summary>
    private DbConnectionConfig? LoadMainConnectionConfig()
    {
        var connectionConfig = _configuration.GetSection(DbConnectionConfig.SectionKey).Get<DbConnectionConfig>();
        if (connectionConfig != null && string.IsNullOrWhiteSpace(connectionConfig.ConfigId?.ToString()))
        {
            connectionConfig.ConfigId = SqlSugarConst.MainConfigId;
        }

        return connectionConfig;
    }

    /// <summary>
    /// 获取库列表
    /// </summary>
    /// <returns></returns>
    [DisplayName("获取库列表")]
    public List<string> GetList()
    {
        var connectionConfig = LoadMainConnectionConfig();
        return connectionConfig == null ? new List<string>() : new List<string> { connectionConfig.ConfigId?.ToString() ?? string.Empty };
    }

    /// <summary>
    /// 获取字段列表
    /// </summary>
    /// <param name="input">查询条件（表名 + ConfigId）</param>
    /// <returns></returns>
    [DisplayName("获取字段列表")]
    [HttpGet("columnList")]
    public List<DbColumnResponse> GetColumnList([FromQuery] GetColumnListRequest input)
    {
        var db = _db.GetDatabaseScope(input.ConfigId);
        if (string.IsNullOrWhiteSpace(input.TableName))
        {
            return new List<DbColumnResponse>();
        }

        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        return db.DbMaintenance.GetColumnInfosByTableName(input.TableName, false).Adapt<List<DbColumnResponse>>();
    }

    /// <summary>
    /// 获取数据库数据类型列表
    /// </summary>
    /// <param name="configId"></param>
    /// <returns></returns>
    [DisplayName("获取数据库数据类型列表")]
    public List<string> GetDbTypeList(string configId = SqlSugarConst.MainConfigId)
    {
        var db = _db.GetDatabaseScope(configId);
        return db.DbMaintenance.GetDbTypes().OrderBy(u => u).ToList();
    }

    /// <summary>
    /// 增加列
    /// </summary>
    /// <param name="input"></param>
    [ApiDescriptionSettings(Name = "AddColumn")]
    [HttpPost]
    [DisplayName("增加列")]
    public void AddColumn(DbColumnRequest input)
    {
        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        var column = new DbColumnInfo
        {
            ColumnDescription = input.ColumnDescription,
            DbColumnName = input.DbColumnName,
            IsIdentity = input.IsIdentity == 1,
            IsNullable = input.IsNullable == 1,
            IsPrimarykey = input.IsPrimarykey == 1,
            Length = input.Length,
            DecimalDigits = input.DecimalDigits,
            DataType = input.DataType,
        };
        var db = GetValidConnection(input.ConfigId);
        db.DbMaintenance.AddColumn(input.TableName, column);
        db.DbMaintenance.AddColumnRemark(input.DbColumnName, input.TableName, input.ColumnDescription);
        if (column.IsPrimarykey)
        {
            db.DbMaintenance.AddPrimaryKey(input.TableName, input.DbColumnName);
        }
    }

    /// <summary>
    /// 删除列
    /// </summary>
    /// <param name="input"></param>
    [ApiDescriptionSettings(Name = "DeleteColumn")]
    [HttpPost]
    [DisplayName("删除列")]
    public void DeleteColumn(DeleteDbColumnRequest input)
    {
        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        var db = GetValidConnection(input.ConfigId);
        db.DbMaintenance.DropColumn(input.TableName, input.DbColumnName);
    }

    /// <summary>
    /// 编辑列
    /// </summary>
    /// <param name="input"></param>
    [ApiDescriptionSettings(Name = "UpdateColumn")]
    [HttpPost]
    [DisplayName("编辑列")]
    public void UpdateColumn(UpdateDbColumnRequest input)
    {
        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        var db = GetValidConnection(input.ConfigId);
        db.DbMaintenance.RenameColumn(input.TableName, input.OldColumnName, input.ColumnName);
        // PostgreSQL 的 COMMENT 直接覆盖旧值，驱动不支持先查询备注是否存在。
        if (db.CurrentConnectionConfig.DbType != SqlSugar.DbType.PostgreSQL && db.DbMaintenance.IsAnyColumnRemark(input.ColumnName, input.TableName))
        {
            db.DbMaintenance.DeleteColumnRemark(input.ColumnName, input.TableName);
        }

        db.DbMaintenance.AddColumnRemark(input.ColumnName, input.TableName, string.IsNullOrWhiteSpace(input.Description) ? input.ColumnName : input.Description);
    }

    /// <summary>
    /// 获取表列表
    /// </summary>
    /// <param name="configId">ConfigId</param>
    /// <returns></returns>
    [DisplayName("获取表列表")]
    public List<DbTableInfo> GetTableList(string configId = SqlSugarConst.MainConfigId)
    {
        var db = _db.GetDatabaseScope(configId);
        return db.DbMaintenance.GetTableInfoList(false);
    }

    /// <summary>
    /// 增加表
    /// </summary>
    /// <param name="input"></param>
    [ApiDescriptionSettings(Name = "AddTable")]
    [HttpPost]
    [DisplayName("增加表")]
    public void AddTable(DbTableRequest input)
    {
        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        if (input.DbColumnInfoList == null || !input.DbColumnInfoList.Any())
        {
            throw BusinessError.Oh(DatabaseErrorCode.ColumnsRequired);
        }

        if (input.DbColumnInfoList.GroupBy(u => u.DbColumnName).Any(u => u.Count() > 1))
        {
            throw BusinessError.Oh(DatabaseErrorCode.DuplicateFieldNameForbidden);
        }

        var db = GetValidConnection(input.ConfigId);
        // 前缀已由 EnsurePhysicalTableAllowed 校验。动态类型也须参与与静态实体相同的归属检查。
        var marker = ResolveDatabaseOwnership(input.ConfigId) == DatabaseOwnership.Business
            ? typeof(BusinessTableAttribute)
            : input.TableName.StartsWith("global_", StringComparison.Ordinal) ? typeof(GlobalTableAttribute) : typeof(PlatformTableAttribute);
        static CustomAttributeBuilder MapAttribute<T>(T attribute, params string[] names) where T : Attribute
        {
            var properties = names.Select(name => typeof(T).GetProperty(name)!).ToArray();
            return new CustomAttributeBuilder(typeof(T).GetConstructor(Type.EmptyTypes)!, Array.Empty<object>(),
                properties, properties.Select(property => property.GetValue(attribute)!).ToArray());
        }

        var attributes = new List<CustomAttributeBuilder>
        {
            new(marker.GetConstructor(Type.EmptyTypes)!, Array.Empty<object>()),
            MapAttribute(new SugarTable { TableName = input.TableName, TableDescription = input.Description },
                nameof(SugarTable.TableName), nameof(SugarTable.TableDescription)),
        };
        var properties = new List<PropertyMetadata>();
        input.DbColumnInfoList.ForEach(u =>
        {
            var columnName = u.DbColumnName?.Trim() ?? string.Empty;
            var dbColumnName = UtilMethods.ToUnderLine(columnName);
            // 虚拟类都默认string类型，具体以列数据类型为准
            var column = new SugarColumn
            {
                IsPrimaryKey = u.IsPrimarykey == 1,
                IsIdentity = u.IsIdentity == 1,
                ColumnDataType = u.DataType,
                Length = u.Length,
                IsNullable = u.IsNullable == 1,
                DecimalDigits = u.DecimalDigits,
                ColumnDescription = u.ColumnDescription,
            };
            var metadata = MapAttribute(column, nameof(SugarColumn.IsPrimaryKey), nameof(SugarColumn.IsIdentity),
                nameof(SugarColumn.ColumnDataType), nameof(SugarColumn.Length), nameof(SugarColumn.IsNullable),
                nameof(SugarColumn.DecimalDigits), nameof(SugarColumn.ColumnDescription));
            properties.Add(new PropertyMetadata { Name = dbColumnName, Type = typeof(string), CustomAttributes = new() { metadata } });
        });
        var entity = DynamicBuilderHelper.CreateDynamicClass(input.TableName, properties, classCustomAttributes: attributes);
        // CodeFirst 对已有表会尝试更新，新增授权不得用于改变现有表。
        var physicalName = SqlSugarEntityBoundary.GetPhysicalTableName(entity, input.TableName);
        EnsurePhysicalTableAllowed(input.ConfigId, physicalName);
        if (db.DbMaintenance.IsAnyTable(physicalName, false))
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }
        db.CodeFirst.InitTables(entity);
    }

    /// <summary>
    /// 删除表
    /// </summary>
    /// <param name="input"></param>
    [ApiDescriptionSettings(Name = "DeleteTable")]
    [HttpPost]
    [DisplayName("删除表")]
    public void DeleteTable(DeleteDbTableRequest input)
    {
        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        var db = GetValidConnection(input.ConfigId);
        db.DbMaintenance.DropTable(input.TableName);
    }

    /// <summary>
    /// 编辑表
    /// </summary>
    /// <param name="input"></param>
    [ApiDescriptionSettings(Name = "UpdateTable")]
    [HttpPost]
    [DisplayName("编辑表")]
    public void UpdateTable(UpdateDbTableRequest input)
    {
        EnsurePhysicalTableAllowed(input.ConfigId, input.OldTableName);
        EnsurePhysicalTableAllowed(input.ConfigId, input.TableName);
        var db = GetValidConnection(input.ConfigId);
        db.DbMaintenance.RenameTable(input.OldTableName, input.TableName);
        try
        {
            if (db.DbMaintenance.IsAnyTableRemark(input.TableName))
            {
                db.DbMaintenance.DeleteTableRemark(input.TableName);
            }
            else
            {
                db.DbMaintenance.AddTableRemark(input.TableName, input.Description);
            }
        }
        catch (NotSupportedException)
        {
            //Ignore 不支持该方法则不处理
        }
    }

    /// <summary>
    /// 校验并获取数据库连接配置
    /// </summary>
    private DbConnectionConfig GetValidConfig(string configId)
    {
        var connectionConfig = LoadMainConnectionConfig();
        return connectionConfig != null && connectionConfig.ConfigId?.ToString() == configId ? connectionConfig : throw BusinessError.Oh("数据库连接配置不存在");
    }

    /// <summary>
    /// 校验 ConfigId 并获取数据库连接
    /// </summary>
    private SqlSugarScopeProvider GetValidConnection(string configId)
    {
        if (string.IsNullOrWhiteSpace(configId))
        {
            throw BusinessError.Oh("数据库连接配置不存在");
        }

        return _db.GetDatabaseScope(configId);
    }

    private static void EnsurePhysicalTableAllowed(string configId, string tableName)
    {
        var databaseOwnership = ResolveDatabaseOwnership(configId);
        if (!SqlSugarEntityBoundary.IsPhysicalTableNameAllowedForDatabase(databaseOwnership, tableName))
        {
            throw BusinessError.Oh($"表名 {tableName} 不符合当前数据库 {configId} 的物理前缀边界。主库可操作 system_/global_ 前缀表与无前缀业务表。");
        }
    }

    private static DatabaseOwnership ResolveDatabaseOwnership(string configId)
    {
        if (configId == SqlSugarConst.MainConfigId)
        {
            return DatabaseOwnership.System;
        }

        return DatabaseOwnership.Business;
    }
}