using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;
using System.Text.Json;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Option;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Hub;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.PlatformJwt;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SignalR;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Enum;
using GameFrameX.Web.Api.ApiRouting;
using GameFrameX.Web.Api.DependencyInjection;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 宿主管线级授权回归（SQLite）：真实 Kestrel 宿主、真实 MVC 服务控制器约定与路由、真实全局授权策略与 <see cref="JwtHandler"/>、
/// 真实端点目录启动同步、真实服务与 SqlSugar 单主库。数据库为临时 SQLite 文件。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class AuthorizationPipelineTests : AuthorizationPipelineTestSuite, IClassFixture<AuthorizationPipelineTests.SqliteFixture>
{
    public AuthorizationPipelineTests(SqliteFixture fixture)
    {
        Fixture = fixture;
    }

    protected override PipelineFixture Fixture { get; }


    /// <summary>
    /// 临时 SQLite 文件库夹具。
    /// </summary>
    public sealed class SqliteFixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
    }
}
