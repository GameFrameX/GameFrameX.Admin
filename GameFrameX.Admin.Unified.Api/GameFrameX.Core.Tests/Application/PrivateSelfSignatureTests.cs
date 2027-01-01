using System.Security.Claims;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.File;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;
using GameFrameX.ObjectStorage.Abstract;
using GameFrameX.ObjectStorage.Local;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>真实数据库和本地适配器读流验证，不以身份声明代替有效账号及所有者校验。</summary>
[Collection("MenuSeedCatalog")]
public sealed class PrivateSelfSignatureTests
{
    [Fact]
    public async Task SelfSignature_RequiresActiveOwnerAndLiveFile_AndNeverRedirects()
    {
        Cache.SqlSugarCache.Configure(new Cache.MemoryCacheService());
        using (var isolated = PostgresTestDatabase.CreateRequired())
        {
            var root = Path.Combine(Path.GetTempPath(), $"gfx_self_signature_{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            var config = isolated.BuildDbConfig("main", false);
            SqlSugarSetup.SetDbConfig(config);
            using (var db = new SqlSugarScope(config))
            {
                var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = root });
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Services.AddSingleton<ISqlSugarClient>(db);
                await using (var app = builder.Build())
                {
                    app.UseManagedFileStaticAccess();
                    app.UseStaticFiles();
                    LocalObjectStorageAdapter.Configure(app.Environment);
                    db.CodeFirst.InitTables(typeof(FileEntity), typeof(UserEntity), typeof(SystemUserEntity), typeof(ObjectStorageConfigEntity));
                    var owner = new UserEntity
                    {
                        Id = 71, Account = "private-owner", RealName = "private-owner", Password = "", AccountType = AccountTypeEnum.SystemAdmin,
                        Signature = "Upload/Signature/1001.png", IsEnabled = true, IsDeleted = false
                    };
                    foreach (var property in typeof(UserEntity).GetProperties().Where(property => property.PropertyType == typeof(string) && property.CanWrite))
                    {
                        if (property.GetValue(owner) == null)
                        {
                            property.SetValue(owner, string.Empty);
                        }
                    }

                    await db.Insertable(owner).ExecuteCommandAsync();
                    await db.Insertable(new FileEntity
                    {
                        Id = 1001, FileScope = "Self", SourceModule = "signature", OwnerUserId = 71,
                        Provider = "local", FilePath = "Upload/Signature", Suffix = ".png", Url = "https://storage.test/Upload/Signature/1001.png", IsDeleted = false
                    }).ExecuteCommandAsync();
                    Directory.CreateDirectory(root + "/Upload/Signature");
                    await File.WriteAllTextAsync(root + "/Upload/Signature/1001.png", "private-signature-bytes");
                    var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
                    var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimConst.UserId, "71"),
                        new Claim(ClaimConst.AccountType, ((int)AccountTypeEnum.SystemAdmin).ToString())
                    }, "test"));
                    var service = new FileService(new CurrentUserContext(accessor), new SqlSugarRepository<FileEntity>(db),
                        new SqlSugarRepository<ObjectStorageConfigEntity>(db), new DefaultObjectStorageAdapterFactory(), app.Services,
                        NullLogger<FileService>.Instance);
                    try
                    {
                        await Denied(service, 401);
                        accessor.HttpContext.User = principal;
                        var response = Assert.IsType<FileStreamResult>(await service.SelfSignatureAsync());
                        using (response.FileStream)
                        {
                            using (var reader = new StreamReader(response.FileStream))
                            {
                                Assert.Equal("private-signature-bytes", await reader.ReadToEndAsync());
                            }
                        }

                        Assert.Equal("no-store", accessor.HttpContext.Response.Headers.CacheControl);
                        Assert.False(accessor.HttpContext.Response.Headers.ContainsKey("Location"));
                        // 本地同名文件确实存在，远端缺配置或配置已失效都不得回落到本地。
                        await db.Updateable<FileEntity>().SetColumns(row => row.Provider == "aliyunoss").Where(row => row.Id == 1001).ExecuteCommandAsync();
                        await Denied(service, 404);
                        await db.Updateable<FileEntity>().SetColumns(row => row.Provider == "local").SetColumns(row => row.StorageConfigId == 9999).Where(row => row.Id == 1001).ExecuteCommandAsync();
                        await Denied(service, 404);
                        await db.Updateable<FileEntity>().SetColumns(row => row.StorageConfigId == null).Where(row => row.Id == 1001).ExecuteCommandAsync();
                        await db.Updateable<FileEntity>().SetColumns(row => row.OwnerUserId == 72).Where(row => row.Id == 1001).ExecuteCommandAsync();
                        await Denied(service, 404);
                        await db.Updateable<FileEntity>().SetColumns(row => row.OwnerUserId == 71).SetColumns(row => row.IsDeleted == true).Where(row => row.Id == 1001).ExecuteCommandAsync();
                        await Denied(service, 404);
                        await db.Updateable<UserEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == 71).ExecuteCommandAsync();
                        await Denied(service, 401);
                        await app.StartAsync();
                        using (var anonymous = new HttpClient())
                        {
                            Assert.Equal(global::System.Net.HttpStatusCode.NotFound, (await anonymous.GetAsync(app.Urls.Single() + "/Upload/Signature/1001.png")).StatusCode);
                        }
                    }
                    finally
                    {
                        accessor.HttpContext = null;
                        await app.StopAsync();
                        db.Dispose();
                        Directory.Delete(root, true);
                    }
                }
            }
        }
    }

    private static async Task Denied(FileService service, int status)
    {
        var failure = await Assert.ThrowsAsync<BusinessException>(() => service.SelfSignatureAsync());
        Assert.Equal(status, failure.HttpStatusCode);
    }
}