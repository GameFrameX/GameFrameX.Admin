using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Core.Const.MenuSeed;

/// <summary>需要独立授权的运营动作。新增目录项不复制历史页面、自动按钮或默认平台角色的授权。</summary>
public static class ExplicitActionMenus
{
    private sealed record ActionDefinition(string Key, string Parent, string Permission, string Label, string Title);

    private static readonly ActionDefinition[] Definitions =
    {
        new("sessionKey:rotate", "route:sessionKeyEntity", "sessionKey:rotate", "rotate", "轮换密钥"),
        new("sessionKey:renew", "route:sessionKeyEntity", "sessionKey:renew", "renew", "续租密钥"),
        new("sessionKey:enable", "route:sessionKeyEntity", "sessionKey:enable", "enable", "启用"),
        new("sessionKey:disable", "route:sessionKeyEntity", "sessionKey:disable", "disable", "禁用"),
        new("appSignatureKey:rotate", "route:appSignatureKeyEntity", "appSignatureKey:rotate", "rotate", "轮换密钥"),
        new("appSignatureKey:renew", "route:appSignatureKeyEntity", "appSignatureKey:renew", "renew", "续租密钥"),
        new("appSignatureKey:enable", "route:appSignatureKeyEntity", "appSignatureKey:enable", "enable", "启用"),
        new("appSignatureKey:disable", "route:appSignatureKeyEntity", "appSignatureKey:disable", "disable", "禁用"),
        new("gameLoginTicketKey:rotate", "route:gameLoginTicketKeyEntity", "gameLoginTicketKey:rotate", "rotate", "轮换密钥"),
        new("gameLoginTicketKey:enable", "route:gameLoginTicketKeyEntity", "gameLoginTicketKey:enable", "enable", "启用"),
        new("gameLoginTicketKey:disable", "route:gameLoginTicketKeyEntity", "gameLoginTicketKey:disable", "disable", "禁用"),
        new("gameAreaEntity:open", "route:gameAreaEntity", "gameArea:open", "open", "开服"),
        new("gameAreaEntity:stop", "route:gameAreaEntity", "gameArea:stop", "stop", "停服"),
        new("gameAreaEntity:restart", "route:gameAreaEntity", "gameArea:restart", "restart", "重启区服"),
        new("gameAreaEntity:disableDelete", "route:gameAreaEntity", "gameArea:disableDelete", "disableDelete", "停用并移除区服"),
        new("gameAppAssetPackageVersion:return", "route:gameAppAssetPackageVersion", "gameAppAssetPackageVersion:return", "return", "还原资源包版本"),
        new("gameOrderEntity:update", "route:gameOrderEntity", "gameOrder:update", "update", "修改"),
        new("gameWebShopOrderEntity:update", "route:webShopOrderManager", "gameWebShopOrder:update", "update", "修改"),
        new("gameReportEntity:delete", "route:gameReportEntity", "gameReport:delete", "delete", "删除"),
        new("gameReportEntity:update", "route:gameReportEntity", "gameReport:update", "update", "修改"),
        new("gameUserEntity:delete", "route:gameUserEntity", "gameUser:delete", "deactivateProfile", "停用应用玩家档案"),
        new("gameRoleEntity:add", "route:gameRoleEntity", "gameRole:add", "add", "新增"),
        new("gameRoleEntity:delete", "route:gameRoleEntity", "gameRole:delete", "delete", "删除"),
        new("gameRoleEntity:sync", "route:gameRoleEntity", "gameRole:sync", "sync", "同步角色"),
        new("gameRoleEntity:update", "route:gameRoleEntity", "gameRole:update", "update", "修改"),
        new("gameRoleEntity:updateToSandBox", "route:gameRoleEntity", "gameRole:updateToSandBox", "updateToSandBox", "设为沙盒角色"),
        new("gameRoleEntity:updateToUnSandBox", "route:gameRoleEntity", "gameRole:updateToUnSandBox", "updateToUnSandBox", "移出沙盒"),
        new("gamePenaltyAppealEntity:delete", "route:gamePenaltyAppealEntity", "gamePenaltyAppeal:delete", "delete", "删除"),
        new("gamePenaltyAppealEntity:update", "route:gamePenaltyAppealEntity", "gamePenaltyAppeal:update", "update", "修改"),
        new("systemJob:jobClusterList", "route:systemJob", "systemJob:jobClusterList", "jobClusterList", "查看调度集群"),
        new("systemJob:addJobTrigger", "route:systemJob", "systemJob:addJobTrigger", "addJobTrigger", "新增触发器"),
        new("systemJob:cancelSleep", "route:systemJob", "systemJob:cancelSleep", "cancelSleep", "唤醒调度器"),
        new("systemJob:deleteJobTrigger", "route:systemJob", "systemJob:deleteJobTrigger", "deleteJobTrigger", "删除触发器"),
        new("systemJob:jobTriggerList", "route:systemJob", "systemJob:jobTriggerList", "jobTriggerList", "查看触发器"),
        new("systemJob:pauseAllJob", "route:systemJob", "systemJob:pauseAllJob", "pauseAllJob", "暂停全部作业"),
        new("systemJob:pauseJob", "route:systemJob", "systemJob:pauseJob", "pauseJob", "暂停作业"),
        new("systemJob:pauseTrigger", "route:systemJob", "systemJob:pauseTrigger", "pauseTrigger", "暂停触发器"),
        new("systemJob:persistAll", "route:systemJob", "systemJob:persistAll", "persistAll", "持久化全部作业"),
        new("systemJob:runJob", "route:systemJob", "systemJob:runJob", "runJob", "执行作业"),
        new("systemJob:startAllJob", "route:systemJob", "systemJob:startAllJob", "startAllJob", "启动全部作业"),
        new("systemJob:startJob", "route:systemJob", "systemJob:startJob", "startJob", "启动作业"),
        new("systemJob:startTrigger", "route:systemJob", "systemJob:startTrigger", "startTrigger", "启动触发器"),
        new("systemJob:updateJobTrigger", "route:systemJob", "systemJob:updateJobTrigger", "updateJobTrigger", "修改触发器"),
        new("systemConfig:batchDelete", "route:systemConfig", "systemConfig:batchDelete", "batchDelete", "批量删除"),
        new("globalDictionaryType:setStatus", "route:systemDict", "globalDictionaryType:setStatus", "setStatus", "变更字典状态"),
        new("systemOpenAccess:createSecret", "route:systemOpenAccess", "systemOpenAccess:createSecret", "createSecret", "生成凭据材料"),
        new("onlineLiveOpsDispatch:dispatch", "route:gmCenter", "onlineLiveOpsDispatch:dispatch", "dispatch", "在线派发"),
        new("systemFile:uploadFileFromBase64", "route:systemFile", "file:uploadFileFromBase64", "uploadFileFromBase64", "上传应用 Base64 文件"),
        new("systemFile:uploadFiles", "route:systemFile", "file:uploadFiles", "uploadFiles", "批量上传应用文件"),
        new("systemFile:platformUploadFile", "route:systemFile", "file:platformUploadFile", "platformUploadFile", "上传平台文件"),
        new("systemFile:platformUploadFileFromBase64", "route:systemFile", "file:platformUploadFileFromBase64", "platformUploadFileFromBase64", "上传平台 Base64 文件"),
        new("systemFile:platformUploadFiles", "route:systemFile", "file:platformUploadFiles", "platformUploadFiles", "批量上传平台文件"),
        new("clientApiPolicy:detail", "route:clientApiPolicyEntity", "clientApiPolicy:detail", "detail", "查看详情"),
        new("gameAppAssetPackageVersionHistory:detail", "gameAppAssetPackageVersion:history", "gameAppAssetPackageVersionHistory:detail", "detail", "查看详情"),
        new("gameAppPackage:detail", "route:gameAppPackage", "gameAppPackage:detail", "detail", "查看详情"),
        new("gameLoginTicketKey:detail", "route:gameLoginTicketKeyEntity", "gameLoginTicketKey:detail", "detail", "查看详情"),
        new("gameOnlinePlayerSegment:detail", "route:onlinePlayerSegment", "gameOnlinePlayerSegment:detail", "detail", "查看详情"),
        new("gamePaymentConfig:detail", "route:gamePaymentConfigEntity", "gamePaymentConfig:detail", "detail", "查看详情"),
        new("gamePenaltyAppeal:detail", "route:gamePenaltyAppealEntity", "gamePenaltyAppeal:detail", "detail", "查看详情"),
        new("gameReport:detail", "route:gameReportEntity", "gameReport:detail", "detail", "查看详情"),
        new("globalDictionaryType:detail", "route:systemDict", "globalDictionaryType:detail", "detail", "查看详情"),
        new("sessionKey:detail", "route:sessionKeyEntity", "sessionKey:detail", "detail", "查看详情"),
        new("systemConfig:detail", "route:systemConfig", "systemConfig:detail", "detail", "查看详情"),
        new("systemEmailProvider:detail", "route:systemEmailProviderEntity", "systemEmailProvider:detail", "detail", "查看详情"),
        new("gameHome:overview", "route:home", "gameHome:overview", "gameHomeOverview", "查看运营概览"),
        new("gameHome:onlineTrend", "route:home", "gameHome:onlineTrend", "gameHomeOnlineTrend", "查看在线趋势"),
        new("globalLanguage:selectString", "route:globalConfig", "globalLanguage:selectString", "globalLanguageSelectString", "语言下拉搜索"),
        new("globalPlatform:selectString", "route:globalConfig", "globalPlatform:selectString", "globalPlatformSelectString", "平台下拉搜索"),
        new("globalDictionaryData:add", "route:systemDict", "globalDictionaryData:add", "globalDictionaryDataAdd", "新增字典值"),
        new("globalDictionaryData:delete", "route:systemDict", "globalDictionaryData:delete", "globalDictionaryDataDelete", "删除字典值"),
        new("globalDictionaryData:detail", "route:systemDict", "globalDictionaryData:detail", "globalDictionaryDataDetail", "查看字典值详情"),
        new("globalDictionaryData:page", "route:systemDict", "globalDictionaryData:page", "globalDictionaryDataPage", "查询字典值"),
        new("globalDictionaryData:setStatus", "route:systemDict", "globalDictionaryData:setStatus", "globalDictionaryDataSetStatus", "变更字典值状态"),
        new("globalDictionaryData:update", "route:systemDict", "globalDictionaryData:update", "globalDictionaryDataUpdate", "编辑字典值"),
        new("systemDatabase:list", "route:systemDatabase", "systemDatabase:list", "systemDatabaseList", "查看库表结构"),
        new("systemDatabase:addTable", "route:systemDatabase", "systemDatabase:addTable", "systemDatabaseAddTable", "新建表"),
        new("systemDatabase:deleteTable", "route:systemDatabase", "systemDatabase:deleteTable", "systemDatabaseDeleteTable", "删除表"),
        new("systemDatabase:updateTable", "route:systemDatabase", "systemDatabase:updateTable", "systemDatabaseUpdateTable", "修改表"),
        new("systemDatabase:addColumn", "route:systemDatabase", "systemDatabase:addColumn", "systemDatabaseAddColumn", "新增列"),
        new("systemDatabase:deleteColumn", "route:systemDatabase", "systemDatabase:deleteColumn", "systemDatabaseDeleteColumn", "删除列"),
        new("systemDatabase:updateColumn", "route:systemDatabase", "systemDatabase:updateColumn", "systemDatabaseUpdateColumn", "修改列"),
        new("systemMessage:sendAllUser", "route:systemIntegrationConfig", "systemMessage:sendAllUser", "systemMessageSendAllUser", "发送全员消息"),
        new("systemMessage:sendOtherUser", "route:systemIntegrationConfig", "systemMessage:sendOtherUser", "systemMessageSendOtherUser", "发送给其他用户"),
        new("systemMessage:sendUser", "route:systemIntegrationConfig", "systemMessage:sendUser", "systemMessageSendUser", "发送单人消息"),
        new("systemMessage:sendUsers", "route:systemIntegrationConfig", "systemMessage:sendUsers", "systemMessageSendUsers", "发送多人消息"),
        new("systemMessage:sendEmail", "route:systemEmailProviderEntity", "systemMessage:sendEmail", "systemMessageSendEmail", "发送平台邮件"),
    };

    public static IReadOnlySet<long> Identifiers { get; } = Definitions.Select(action => StableSeedId.Menu(action.Key)).ToHashSet();

    public static IEnumerable<GlobalMenuEntity> Build()
    {
        return Definitions.Select(action => new GlobalMenuEntity
        {
            Id = StableSeedId.Menu(action.Key), Key = action.Key, Pid = StableSeedId.Menu(action.Parent),
            Type = MenuTypeEnum.Button, Permission = action.Permission, Title = action.Title,
            TitleCode = "message.menu.catalogAction." + action.Label, IsHide = true,
            SuperAdminOnly = action.Permission.StartsWith("file:platform", StringComparison.Ordinal),
            IsEnabled = true, IsDeleted = false, OrderNo = 100, CreatedTime = 1706499485,
        });
    }
}
