using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 应用主表与应用成员授权表的物理契约：表名、唯一键与角色用途列。
/// </summary>
public sealed class ApplicationEntitySchemaTests : IDisposable
{
    private readonly ClientApiTestDb _database = new();

    public void Dispose()
    {
        _database.Dispose();
    }

    [Fact]
    public void InitTables_CreatesApplicationTablesWithExpectedPhysicalNames()
    {
        _database.InitBusinessTables(typeof(ApplicationEntity), typeof(ApplicationMemberEntity), typeof(RoleEntity));

        var tables = _database.MainDb.DbMaintenance.GetTableInfoList().Select(u => u.Name).ToList();
        var roleColumns = _database.MainDb.DbMaintenance.GetColumnInfosByTableName("role_entity", false).Select(u => u.DbColumnName).ToList();

        Assert.Contains("application_entity", tables);
        Assert.Contains("application_member_entity", tables);
        Assert.Contains("usage", roleColumns);
        Assert.Contains("is_application_administrator", roleColumns);
    }

    [Fact]
    public void MemberUniqueKey_SameAccountSameRoleInSameApplication_IsRejected()
    {
        _database.InitBusinessTables(typeof(ApplicationEntity), typeof(ApplicationMemberEntity));
        // 成员表的外键要求应用存在，避免用外键错误误判唯一键。
        _database.MainDb.Insertable(new[]
        {
            new ApplicationEntity { Id = 10, Name = "应用甲", Code = "MEMBER_FIRST" },
            new ApplicationEntity { Id = 11, Name = "应用乙", Code = "MEMBER_SECOND" },
        }).ExecuteCommand();
        _database.MainDb.Insertable(new ApplicationMemberEntity { Id = 1, ApplicationId = 10, UserId = 100, RoleId = 1000, }).ExecuteCommand();
        _database.MainDb.Insertable(new ApplicationMemberEntity { Id = 2, ApplicationId = 11, UserId = 100, RoleId = 1000, }).ExecuteCommand();
        _database.MainDb.Insertable(new ApplicationMemberEntity { Id = 3, ApplicationId = 10, UserId = 100, RoleId = 1001, }).ExecuteCommand();

        Assert.ThrowsAny<Exception>(() => _database.MainDb.Insertable(new ApplicationMemberEntity
        {
            Id = 4,
            ApplicationId = 10,
            UserId = 100,
            RoleId = 1000,
        }).ExecuteCommand());
    }

    [Fact]
    public void ApplicationCode_IsUniqueAcrossApplications()
    {
        _database.InitBusinessTables(typeof(ApplicationEntity));
        _database.MainDb.Insertable(new ApplicationEntity { Id = 1, Name = "激战罗马", Code = "ROMA", }).ExecuteCommand();

        Assert.ThrowsAny<Exception>(() => _database.MainDb.Insertable(new ApplicationEntity
        {
            Id = 2,
            Name = "激战罗马二",
            Code = "ROMA",
        }).ExecuteCommand());
    }

    [Fact]
    public void RoleUsage_DefaultsToPlatformForExistingRows()
    {
        _database.InitBusinessTables(typeof(RoleEntity));
        _database.MainDb.Insertable(new RoleEntity { Id = 1, Name = "系统管理员", Code = "sys_admin", }).ExecuteCommand();

        var role = _database.MainDb.Queryable<RoleEntity>().First(u => u.Id == 1);

        Assert.Equal(RoleUsageEnum.Platform, role.Usage);
        Assert.False(role.IsApplicationAdministrator);
    }

    [Fact]
    public void InitTables_OnLegacyRoleTable_AddsUsageColumnsSafelyOnRetry()
    {
        _database.MainDb.CodeFirst.InitTables(typeof(RoleEntity));

        // 模拟旧库：删掉用途列后再跑初始化，应补列并可重复执行。
        _database.MainDb.Ado.ExecuteCommand("ALTER TABLE role_entity DROP COLUMN Usage");
        _database.MainDb.CodeFirst.InitTables(typeof(RoleEntity));
        _database.MainDb.CodeFirst.InitTables(typeof(RoleEntity));
        _database.MainDb.Insertable(new RoleEntity { Id = 1, Name = "旧角色", Code = "legacy", }).ExecuteCommand();

        Assert.Equal(RoleUsageEnum.Platform, _database.MainDb.Queryable<RoleEntity>().First(u => u.Id == 1).Usage);
    }
}
