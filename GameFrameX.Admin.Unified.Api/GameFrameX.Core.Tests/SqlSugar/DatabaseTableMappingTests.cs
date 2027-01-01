using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Application.Platform.DataBase;
using GameFrameX.Application.Platform.DataBase.Dto;
using Microsoft.Extensions.Configuration;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public class DatabaseTableMappingTests
{
    [SugarTable("ExplicitOrderHistory")]
    private sealed class TableMappingExample
    {
        public long Id { get; set; }
    }

    [Fact]
    public void ExplicitTableName_IsConvertedFromDeclaredName()
    {
        using (var database = PostgresTestDatabase.CreateRequired())
        {
            using (var scope = new SqlSugarScope(database.BuildDbConfig("main", false)))
            {
                scope.CodeFirst.InitTables(typeof(TableMappingExample));
                Assert.True(scope.DbMaintenance.IsAnyTable("explicit_order_history", false));
            }
        }
    }

    [Fact]
    public void DynamicTable_UsesMappedNameForCreationAndDuplicateDetection()
    {
        using (var database = PostgresTestDatabase.CreateRequired())
        {
            using (var scope = new SqlSugarScope(database.BuildDbConfig("main", false)))
            {
                var service = new SystemDatabaseService(scope, new ConfigurationBuilder().Build());
                foreach (var tableName in new[] { "system_order_state_probe_entity", "global_order_state_probe_entity" })
                {
                    var request = new DbTableRequest
                    {
                        ConfigId = "main", TableName = tableName, Description = "boundary probe",
                        DbColumnInfoList =
                        {
                            new DbColumnRequest { DbColumnName = "Id", DataType = "bigint", IsPrimarykey = 1 },
                            new DbColumnRequest { DbColumnName = "Name", DataType = "varchar", Length = 32, IsNullable = 1 }
                        }
                    };
                    service.AddTable(request);
                    var duplicate = Assert.Throws<BusinessException>(() => service.AddTable(request));
                    Assert.Equal((int)CommonErrorCode.RecordAlreadyExists, duplicate.Code);
                }

                var denied = Assert.Throws<BusinessException>(() =>
                    service.AddTable(new DbTableRequest { ConfigId = "main", TableName = "game_order_entity" }));
                Assert.Equal((int)DatabaseErrorCode.TableScopeDenied, denied.Code);

                var db = scope.GetConnectionScope("main");
                Assert.True(db.DbMaintenance.IsAnyTable("system_order_state_probe_entity", false));
                Assert.True(db.DbMaintenance.IsAnyTable("global_order_state_probe_entity", false));
            }
        }
    }
}
