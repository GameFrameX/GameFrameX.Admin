using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json.Serialization;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Client.Api.GameUserArchive.Dto;
using GameFrameX.Client.Api.Integrations.Advertisement;
using GameFrameX.Client.Api.RemoteConfig.Dto;
using GameFrameX.Client.Api.Services;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiDtoContractTests
{
    private static readonly Assembly ClientAssembly = typeof(GameAdWebHookController).Assembly;

    [Fact]
    public async Task PublicContracts_UseDtoDirectoryAndDirectionalSuffixes()
    {
        var requests = new HashSet<Type>();
        var responses = new HashSet<Type>();
        using (var host = await ClientApiEndpointCoverageTests.StartClientHost())
        {
            foreach (var endpoint in host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
            {
                var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
                if (action != null)
                {
                    foreach (var parameter in action.MethodInfo.GetParameters())
                    {
                        if (!parameter.IsDefined(typeof(FromServicesAttribute)))
                        {
                            CheckContract(parameter.ParameterType, "Request", requests);
                        }
                    }

                    CheckContract(action.MethodInfo.ReturnType, "Response", responses);
                }
                else if (endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType is { } request)
                {
                    CheckContract(request, "Request", requests);
                }
            }
        }

        foreach (var response in MinimalResponseTypes())
        {
            CheckContract(response, "Response", responses);
        }

        Assert.Contains(typeof(GameAccountLoginRequest), requests);
        Assert.Contains(typeof(GameAccountLoginResponse), responses);
        Assert.Contains(typeof(GameUserArchiveUserBranch), requests);
        Assert.Contains(typeof(GameUserArchiveUserBranch), responses);
        Assert.Equal(typeof(List<GameUserArchiveUserBranch>), new GameUserArchiveUploadRequest().User.GetType());
        Assert.Equal(typeof(List<GameUserArchiveUserBranch>), new GameUserArchiveDownloadResponse().User.GetType());
    }

    // 最小 API 的 IResult 隐去了数据类型。从编译产物读取信封的实际泛型实参，覆盖异步分支和间接返回。
    private static IEnumerable<Type> MinimalResponseTypes()
    {
        using (var stream = File.OpenRead(ClientAssembly.Location))
        using (var reader = new PEReader(stream))
        {
            var metadata = reader.GetMetadataReader();
            for (var index = 1; index <= metadata.GetTableRowCount(TableIndex.MethodSpec); index++)
            {
                var handle = MetadataTokens.MethodSpecificationHandle(index);
                var method = metadata.GetMethodSpecification(handle).Method;
                if (method.Kind != HandleKind.MethodDefinition)
                {
                    continue;
                }

                var definition = ClientAssembly.ManifestModule.ResolveMethod(MetadataTokens.GetToken(method))!;
                if (definition.DeclaringType == typeof(ClientApiEnvelope))
                {
                    // Success<T> 内部转调 Json<T> 时实参仍是开放的 T，只有闭合调用代表具体契约。
                    var implementation = ClientAssembly.ManifestModule.ResolveMethod(
                        MetadataTokens.GetToken(handle), null, definition.GetGenericArguments())!;
                    foreach (var argument in implementation.GetGenericArguments())
                    {
                        if (!argument.ContainsGenericParameters)
                        {
                            yield return argument;
                        }
                    }
                }
            }
        }
    }

    private static void CheckContract(Type type, string suffix, HashSet<Type> visited)
    {
        if (type.IsArray)
        {
            CheckContract(type.GetElementType()!, suffix, visited);
            return;
        }

        foreach (var argument in type.GetGenericArguments())
        {
            CheckContract(argument, suffix, visited);
        }

        if (type.Assembly != ClientAssembly || type.IsEnum || !visited.Add(type))
        {
            return;
        }

        // Google 和 Xsolla 的原始通知字段嵌套结构沿用第三方协议。
        if (type.Namespace == "GameFrameX.Client.Api.Integrations.Payment.Dto.Google" ||
            (type.IsNested && type.Namespace == "GameFrameX.Client.Api.Integrations.Payment.Dto.Xsolla"))
        {
            return;
        }

        Assert.False(type.IsNested, type.FullName);
        Assert.Contains("Dto", type.Namespace!.Split('.'));
        if (type != typeof(GameUserArchiveUserBranch) && type != typeof(RemoteConfigLocation))
        {
            Assert.EndsWith(suffix, type.FullName);
        }

        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition != JsonIgnoreCondition.Always)
            {
                CheckContract(property.PropertyType, suffix, visited);
            }
        }
    }
}
