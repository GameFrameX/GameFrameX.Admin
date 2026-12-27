using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.FeatureSwitch;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Business.Game.Resource;
using GameFrameX.Entity.Business.Game.ServerConfig;
using GameFrameX.Entity.Log;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 应用归属实体的唯一清单，是运行期读写范围、启动种子与引用约束共用的分类依据。
/// 直接归属表以 <see cref="ApplicationIdentifierMember"/> 列隔离各应用的数据；审计实体保留原表，按事件范围与来源模块隔离。
/// 清单按产品契约显式列出，禁止按同名属性推断平台、审计或混合表的归属。
/// </summary>
public static class ApplicationOwnedEntities
{
    /// <summary>直接归属实体共享的 CLR 成员名，物理列名仍由各实体映射决定。</summary>
    public const string ApplicationIdentifierMember = nameof(GameAreaEntity.ApplicationId);

    /// <summary>直接归属实体的唯一清单。</summary>
    public static IReadOnlyList<Type> DirectEntityTypes { get; } = Array.AsReadOnly(new Type[] {
        typeof(AppSignatureKeyEntity), typeof(ChannelDefinitionEntity), typeof(ClientApiPolicyEntity), typeof(EmailConfigEntity),
        typeof(GameAnnouncementEntity), typeof(GameAntiCheatEventEntity), typeof(GameAppAssetPackageEntity), typeof(GameAppAssetPackageVersionEntity),
        typeof(GameAppDeviceEntity), typeof(GameAppDeviceGroupEntity), typeof(GameAppFeatureSwitchEntity), typeof(GameAppOpenAccessEntity),
        typeof(GameAppPackageEntity), typeof(GameAppReleaseVersionEntity), typeof(GameAppRemoteConfigEntity), typeof(GameAppRemoteConfigKeyEntity),
        typeof(GameAppRemoteConfigModeEntity), typeof(GameAppServerConfigEntity), typeof(GameAppVersionDefinitionEntity), typeof(GameAreaClassifyEntity),
        typeof(GameAreaEntity), typeof(GameBannerAnnouncementEntity), typeof(GameClientLocalizationEntity), typeof(GameCommodityEntity),
        typeof(GameDockerTagEntity), typeof(GameGoodsCatalogueEntity), typeof(GameGoodsEntity), typeof(GameHomeOnlineSampleEntity),
        typeof(GameLoginIdentityEntity), typeof(GameLoginTicketKeyEntity), typeof(GameMailCampaignEntity), typeof(GameMailEntity), typeof(GameMailTemplateCategoryEntity),
        typeof(GameMailTemplateEntity), typeof(GameOnlinePlayerSegmentEntity), typeof(GameOrderEntity), typeof(GameOrderFulfillmentEntity),
        typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity), typeof(GamePenaltyEntity), typeof(GamePurchaseOperatorRequestEntity), typeof(GameRankEntryEntity),
        typeof(GameRedeemCodeChannelEntity),
        typeof(GameRedeemCodeEntity), typeof(GameReportEntity), typeof(GameRewardTemplateEntity), typeof(GameRewardTemplateGroupEntity),
        typeof(GameTimeJobEntity), typeof(GameUserArchiveEntity), typeof(GameUserEmailEntity), typeof(GameUserLogoutRecordEntity),
        typeof(GameUserRewardEntity), typeof(GameWebShopEntity), typeof(LogAuditEntity), typeof(LogDiffEntity), typeof(LogExceptionEntity),
        typeof(LogOperationEntity), typeof(LogVisitEntity), typeof(SessionKeyEntity), typeof(OperationsParentMutationEntity),
    });

    /// <summary>审计实体：同样直接归属，但历史事件以事件范围与来源模块隔离，空应用绝不等于全局。</summary>
    public static IReadOnlyList<Type> AuditEntityTypes { get; } = Array.AsReadOnly(new Type[] {
        typeof(LogAuditEntity), typeof(LogDiffEntity), typeof(LogExceptionEntity), typeof(LogOperationEntity), typeof(LogVisitEntity),
        typeof(SystemLogAuditEntity), typeof(SystemLogDiffEntity), typeof(SystemLogExceptionEntity), typeof(SystemLogOperationEntity),
        typeof(SystemLogVisitEntity), typeof(SystemLogOperationArchiveEntity), typeof(SystemLogVisitArchiveEntity),
    });
}
