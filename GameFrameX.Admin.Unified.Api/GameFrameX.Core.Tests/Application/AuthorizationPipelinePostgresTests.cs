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
/// 宿主管线级授权回归（真实 PostgreSQL）：与 <see cref="AuthorizationPipelineTests"/> 同一套断言，数据库换成本机临时容器内新建的专用库。
/// 未配置 <see cref="PostgresTestDatabase.ConnectionStringEnvironmentVariable"/> 或数据库不可达时整类跳过。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class AuthorizationPipelinePostgresTests : AuthorizationPipelineTestSuite, IClassFixture<AuthorizationPipelinePostgresTests.PostgresFixture>
{
    public AuthorizationPipelinePostgresTests(PostgresFixture fixture)
    {
        Fixture = fixture;
    }

    protected override PipelineFixture Fixture { get; }


    /// <summary>
    /// 每个夹具实例新建一个专用 PostgreSQL 测试库，销毁时删除。
    /// </summary>
    public sealed class PostgresFixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public PostgresFixture() : base(usePostgres: true)
        {
        }
    }
}
