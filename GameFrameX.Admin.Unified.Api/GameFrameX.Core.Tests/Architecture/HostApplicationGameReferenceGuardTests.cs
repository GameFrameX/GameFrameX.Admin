using System.Reflection;

namespace GameFrameX.Core.Tests.Architecture;

// 应用层三项目合并为单一 GameFrameX.Application（按运营域重组）后的引用边界守护测试。
// Client.Api / Hub.Api 两个 host 对 GameFrameX.Application 命名空间的可触达面实行
// fail-closed 白名单：host 程序集内所有类型（Controller / Service / 闭包等）的构造函数参数、
// 字段、属性、方法参数与返回值中出现的 Application 层类型，必须逐一登记在下方白名单内。
// 扩展 Client/Hub 对 Application 层的可触达面，需在本测试白名单登记并说明理由；
// 未登记的新引用直接失败，防止 Game 域业务类型向 host 层无序扩散。
public sealed class HostApplicationGameReferenceGuardTests
{
    // 白名单 = 2026-08-21 RemoteConfig 并入批次合并后现状基线（首跑采集）
    private static readonly HashSet<string> ClientApiAllowedReferences = new(StringComparer.Ordinal)
    {
        // GameAccountController 封禁/踢下线联动处罚执行（DI 注入接口）
        "GameFrameX.Application.PlayerCenter.GamePenalty.IGamePenaltyEnforcementService",
        // GameAccountController 用户密码校验（Argon2id 路径）
        "GameFrameX.Application.PlayerCenter.GameUser.GameUserPasswordService",
        // 玩家接口和商城只复用以下建单、查单、支付确认服务及其跨层契约。后台管理服务不对 Client 开放。
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderCaller",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderCreationService",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderException",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderIntent",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderOptions",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderPage",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderPaymentFact",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderPaymentOutcome",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderPaymentService",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderQueryService",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.GamePlayerOrderScope",
        // 网页商城向 GamePlayerOrderCreationService 传入商品奖励，建单快照与发货账本共用同一物品契约。
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto.PropertyItemResponse",
        // GamePlayerOrderController 统一发货账本：支付回调内联投递（DeliverAsync）与渠道退款登记（RecordChannelRefundAsync）
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.GamePlayerOrderFulfillmentDispatcher",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.GamePlayerOrderRefundService",
        // 同一条发货链路的契约面：账本占位（支付确认事务内建行）、投递配置、对账补建与投递结果类型，
        // Client.Api 后台循环与回调共用，不允许再出现第二套账本或第二个投递入口。
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.GamePlayerOrderFulfillmentIntentService",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.FulfillmentOptions",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.GamePlayerOrderFulfillmentReconciliationService",
        "GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.FulfillmentResult",
        //  灰度判定原语唯一化：RemoteConfigRolloutMatcher 委托 Application 层共享实现，
        // 与活动/功能开关投放共用同一套取模 + 白名单旁路语义（原 Client.Api 私有副本已收敛）。
        "GameFrameX.Application.ClientDelivery.Rollout.StableDeviceRolloutMatcher",
        //  活动/功能开关客户端通道：GameFeatureSwitchController 消费 冻结的共享投放解析器，
        // Result/EffectiveItem 为解析器返回值与元素类型（控制器内做 Unix 秒 wire 转换）。
        "GameFrameX.Application.ClientDelivery.FeatureSwitch.FeatureSwitchDeliveryResolver",
        "GameFrameX.Application.ClientDelivery.FeatureSwitch.FeatureSwitchDeliveryResult",
        "GameFrameX.Application.ClientDelivery.FeatureSwitch.FeatureSwitchEffectiveItem",
    };

    private static readonly HashSet<string> HubApiAllowedReferences = new(StringComparer.Ordinal)
    {
        //  Hub 仅保留机器通道；管理区服 DTO 已回收至 Web.Api 业务服务，Hub.Api 对管理业务层零可触达。
        //  活动/功能开关服务器同步通道：FeatureSwitchSyncController 消费 冻结的共享投放解析器，
        // Result/EffectiveItem 为解析器返回值与元素类型（控制器内做 Unix 秒 wire 转换）。
        "GameFrameX.Application.ClientDelivery.FeatureSwitch.FeatureSwitchDeliveryResolver",
        "GameFrameX.Application.ClientDelivery.FeatureSwitch.FeatureSwitchDeliveryResult",
        "GameFrameX.Application.ClientDelivery.FeatureSwitch.FeatureSwitchEffectiveItem",
    };

    [Fact]
    public void ClientApi_ReferencesToApplicationGame_AreWhitelisted()
    {
        var hostAssembly = Assembly.Load("GameFrameX.Client.Api");
        var actual = CollectApplicationGameReferences(hostAssembly);

        var unexpected = actual.Except(ClientApiAllowedReferences).Order(StringComparer.Ordinal).ToList();
        Assert.True(unexpected.Count == 0,
                    "GameFrameX.Client.Api 出现未登记的 Application 层类型引用。扩展 Client/Hub 对 Application 层的可触达面，" +
                    "需在本测试白名单登记并说明理由。未登记引用:" + Environment.NewLine + string.Join(Environment.NewLine, unexpected));
    }

    [Fact]
    public void HubApi_ReferencesToApplicationGame_AreWhitelisted()
    {
        var hostAssembly = Assembly.Load("GameFrameX.Hub.Api");
        var actual = CollectApplicationGameReferences(hostAssembly);

        var unexpected = actual.Except(HubApiAllowedReferences).Order(StringComparer.Ordinal).ToList();
        Assert.True(unexpected.Count == 0,
                    "GameFrameX.Hub.Api 出现未登记的 Application 层类型引用。扩展 Client/Hub 对 Application 层的可触达面，" +
                    "需在本测试白名单登记并说明理由。未登记引用:" + Environment.NewLine + string.Join(Environment.NewLine, unexpected));
    }

    /// <summary>枚举 host 程序集所有类型声明成员（构造函数参数 / 字段 / 属性 / 方法参数与返回值）中出现的 Application 层类型全名。</summary>
    private static HashSet<string> CollectApplicationGameReferences(Assembly hostAssembly)
    {
        var references = new HashSet<string>(StringComparer.Ordinal);
        const BindingFlags memberFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var type in hostAssembly.GetTypes())
        {
            foreach (var constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                foreach (var parameter in constructor.GetParameters())
                {
                    Collect(parameter.ParameterType, references);
                }
            }

            foreach (var field in type.GetFields(memberFlags))
            {
                Collect(field.FieldType, references);
            }

            foreach (var property in type.GetProperties(memberFlags))
            {
                Collect(property.PropertyType, references);
            }

            foreach (var method in type.GetMethods(memberFlags))
            {
                if (method.IsSpecialName)
                {
                    continue;
                }

                Collect(method.ReturnType, references);
                foreach (var parameter in method.GetParameters())
                {
                    Collect(parameter.ParameterType, references);
                }
            }
        }

        return references;
    }

    /// <summary>递归展开数组 / 指针 / byref 元素类型与泛型参数位置，收集命名空间以 GameFrameX.Application. 开头的类型。</summary>
    private static void Collect(Type? type, HashSet<string> references)
    {
        if (type is null)
        {
            return;
        }

        if (type.IsArray || type.IsPointer || type.IsByRef)
        {
            Collect(type.GetElementType(), references);
            return;
        }

        if (type.IsGenericParameter)
        {
            return;
        }

        if (type.IsGenericType && !type.IsGenericTypeDefinition)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                Collect(argument, references);
            }

            return;
        }

        if (type.Namespace is not null && type.Namespace.StartsWith("GameFrameX.Application.", StringComparison.Ordinal))
        {
            references.Add(type.FullName ?? type.Namespace);
        }
    }
}
