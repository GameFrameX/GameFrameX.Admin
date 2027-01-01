-- psql -f update-menu-routes.sql ；回滚时添加 -v rollback=true
\set ON_ERROR_STOP on
\if :{?rollback}
\else
\set rollback false
\endif
BEGIN;
LOCK TABLE global_menu_entity IN SHARE ROW EXCLUSIVE MODE;
CREATE TEMP TABLE menu_routes (
    id bigint PRIMARY KEY, key text UNIQUE, previous_path text, updated_path text,
    previous_component text, updated_component text, expected_redirect text
) ON COMMIT DROP;
INSERT INTO menu_routes VALUES
(34586757242182, 'route:dashboard', '/dashboard', '/application/:applicationId/dashboard', 'Layout', 'Layout', NULL),
(15716001388912, 'route:home', '/dashboard/home', '/application/:applicationId/dashboard/home', '/dashboard/home/index', '/application/dashboard/home/index', NULL),
(51186723609481, 'route:serverCenter', '/serverCenter', '/application/:applicationId/serverCenter', 'Layout', 'Layout', NULL),
(22003981835398, 'route:noticeCenter', '/noticeCenter', '/application/:applicationId/noticeCenter', 'Layout', 'Layout', NULL),
(49756324020929, 'route:gmCenter', '/gmCenter', '/application/:applicationId/gmCenter', 'Layout', 'Layout', NULL),
(42182821308946, 'route:commerceCenter', '/commerceCenter', '/application/:applicationId/commerceCenter', 'Layout', 'Layout', NULL),
(43455249374327, 'route:clientDelivery', '/clientDelivery', '/application/:applicationId/clientDelivery', 'Layout', 'Layout', NULL),
(5496903362170, 'route:audit', '/audit', '/platform/audit', 'Layout', 'Layout', NULL),
(9801961005439, 'route:system', '/system', '/platform/system', 'Layout', 'Layout', NULL),
(8087647200116, 'route:systemUser', '/system/user', '/platform/system/user', '/system/user/index', '/platform/system/user/index', NULL),
(16457994308585, 'route:systemRole', '/system/role', '/platform/system/role', '/system/role/index', '/platform/system/role/index', NULL),
(63869426746004, 'route:systemUserCenter', '/system/userCenter', '/platform/system/userCenter', '/system/user/component/UserCenter', '/platform/system/user/component/UserCenter', NULL),
(60895142771069, 'route:systemIntegrationConfig', '/system/integrationConfig', '/platform/system/integrationConfig', NULL, NULL, NULL),
(36648416369090, 'route:objectStorageConfigEntity', '/system/objectStorageConfigEntity', '/platform/system/objectStorageConfigEntity', '/system/objectStorageConfigEntity/index', '/platform/system/objectStorageConfigEntity/index', NULL),
(19980125008203, 'route:systemFile', '/system/file', '/platform/system/file', '/system/file/index', '/platform/system/file/index', NULL),
(41473409873498, 'route:systemVisLog', '/audit/logVisit', '/application/:applicationId/audit/logVisit', '/audit/logVisit/index', '/application/audit/logVisit/index', NULL),
(43910185303301, 'route:systemOpLog', '/audit/logOperation', '/application/:applicationId/audit/logOperation', '/audit/logOperation/index', '/application/audit/logOperation/index', NULL),
(47994993286661, 'route:systemExLog', '/audit/logException', '/application/:applicationId/audit/logException', '/audit/logException/index', '/application/audit/logException/index', NULL),
(52599064961495, 'route:systemDiffLog', '/audit/logDiff', '/application/:applicationId/audit/logDiff', '/audit/logDiff/index', '/application/audit/logDiff/index', NULL),
(17817459154245, 'route:globalChannelDefinition', '/system/globalChannelDefinition', '/platform/system/globalChannelDefinition', '/system/globalChannelDefinition/index', '/platform/system/globalChannelDefinition/index', NULL),
(53947401537292, 'route:develop', '/system/develop', '/platform/system/develop', 'Layout', 'Layout', NULL),
(16732121725987, 'route:doc', '/system/doc', '/platform/system/doc', 'Layout', 'Layout', NULL),
(12822306578449, 'route:systemMenu', '/system/menu', '/platform/system/menu', '/system/menu/index', '/platform/system/menu/index', NULL),
(28774200774189, 'route:systemConfig', '/system/config', '/platform/system/config', '/system/config/index', '/platform/system/config/index', NULL),
(37096491803906, 'route:systemDict', '/system/dict', '/platform/system/dict', '/system/dict/index', '/platform/system/dict/index', NULL),
(52367881244329, 'route:systemJob', '/system/job', '/platform/system/job', '/system/job/index', '/platform/system/job/index', NULL),
(21691141661917, 'route:systemOpenAccess', '/system/openAccess', '/platform/system/openAccess', '/system/openAccess/index', '/platform/system/openAccess/index', NULL),
(8367495398748, 'route:platformCaptchaConfig', '/system/platformCaptchaConfig', '/platform/system/platformCaptchaConfig', '/system/platformCaptchaConfig/index', '/platform/system/platformCaptchaConfig/index', NULL),
(32624288308941, 'route:systemEmailProviderEntity', '/system/systemEmailProvider', '/platform/system/systemEmailProvider', '/system/systemEmailProvider/index', '/platform/system/systemEmailProvider/index', NULL),
(63607015741596, 'route:systemDatabase', '/system/database', '/platform/system/database', '/system/database/index', '/platform/system/database/index', NULL),
(61536519960458, 'route:systemBackendGuide', '/system/backend', '/platform/system/backend', 'layout/routerView/link', 'layout/routerView/link', NULL),
(28870648529678, 'route:systemSqlSugar', '/system/SqlSugar', '/platform/system/SqlSugar', 'layout/routerView/link', 'layout/routerView/link', NULL),
(32491469492696, 'route:globalConfig', '/system/globalConfig', '/platform/system/globalConfig', 'Layout', 'Layout', NULL),
(37776586985271, 'route:platformJwtConfig', '/system/platformJwtConfig', '/platform/system/platformJwtConfig', '/system/platformJwtConfig/index', '/platform/system/platformJwtConfig/index', NULL),
(4083098379443, 'route:platformRateLimitConfig', '/system/platformRateLimitConfig', '/platform/system/platformRateLimitConfig', '/system/platformRateLimitConfig/index', '/platform/system/platformRateLimitConfig/index', NULL),
(42419358517024, 'route:platformLoggingConfig', '/system/platformLoggingConfig', '/platform/system/platformLoggingConfig', '/system/platformLoggingConfig/index', '/platform/system/platformLoggingConfig/index', NULL),
(45969511266295, 'route:platformPasswordPolicyConfig', '/system/platformPasswordPolicyConfig', '/platform/system/platformPasswordPolicyConfig', '/system/platformPasswordPolicyConfig/index', '/platform/system/platformPasswordPolicyConfig/index', NULL),
(37338240820626, 'route:serverConfig', '/clientDelivery/serverConfig', '/application/:applicationId/clientDelivery/serverConfig', '/clientDelivery/serverConfig/index', '/application/clientDelivery/serverConfig/index', NULL),
(44580159983959, 'route:featureSwitch', '/clientDelivery/featureSwitch', '/application/:applicationId/clientDelivery/featureSwitch', '/clientDelivery/featureSwitch/index', '/application/clientDelivery/featureSwitch/index', NULL),
(54345624256161, 'route:remoteConfig', '/clientDelivery/remoteConfig/config', '/application/:applicationId/clientDelivery/remoteConfig/config', '/clientDelivery/remoteConfig/index', '/application/clientDelivery/remoteConfig/index', NULL),
(12270275050324, 'route:configKey', '/clientDelivery/remoteConfig/configKey', '/application/:applicationId/clientDelivery/remoteConfig/configKey', '/clientDelivery/remoteConfig/contentKeyConfig/index', '/application/clientDelivery/remoteConfig/contentKeyConfig/index', NULL),
(11303526805111, 'route:configMode', '/clientDelivery/remoteConfig/configMode', '/application/:applicationId/clientDelivery/remoteConfig/configMode', '/clientDelivery/remoteConfig/modeConfig/index', '/application/clientDelivery/remoteConfig/modeConfig/index', NULL),
(24225471813696, 'route:device', '/clientDelivery/device/deviceList', '/application/:applicationId/clientDelivery/device/deviceList', '/clientDelivery/device/device/index', '/application/clientDelivery/device/device/index', NULL),
(18883714375081, 'route:deviceGroup', '/clientDelivery/device/deviceGroup', '/application/:applicationId/clientDelivery/device/deviceGroup', '/clientDelivery/device/group/index', '/application/clientDelivery/device/group/index', NULL),
(63319518332387, 'route:gameAppAssetPackage', '/clientDelivery/resource/assetPackage', '/application/:applicationId/clientDelivery/resource/assetPackage', '/clientDelivery/resource/assetPackage/index', '/application/clientDelivery/resource/assetPackage/index', NULL),
(2879987713089, 'route:channelDefinition', '/clientDelivery/channelDefinition', '/application/:applicationId/clientDelivery/channelDefinition', '/clientDelivery/channelDefinition/index', '/application/clientDelivery/channelDefinition/index', NULL),
(50983819284493, 'route:gameAppReleaseVersion', '/clientDelivery/release/appReleaseVersion', '/application/:applicationId/clientDelivery/release/appReleaseVersion', '/clientDelivery/release/appReleaseVersion/index', '/application/clientDelivery/release/appReleaseVersion/index', NULL),
(10458259528065, 'route:gameAppAssetPackageVersion', '/clientDelivery/release/assetPackageVersion', '/application/:applicationId/clientDelivery/release/assetPackageVersion', '/clientDelivery/release/assetPackageVersion/index', '/application/clientDelivery/release/assetPackageVersion/index', NULL),
(63253371962743, 'route:gameAppVersionDefinition', '/clientDelivery/release/versionDefinition', '/application/:applicationId/clientDelivery/release/versionDefinition', '/clientDelivery/release/versionDefinition/index', '/application/clientDelivery/release/versionDefinition/index', NULL),
(2947848169467, 'route:gameAppOpenAccess', '/clientDelivery/gameAppOpenAccess', '/application/:applicationId/clientDelivery/gameAppOpenAccess', '/clientDelivery/gameAppOpenAccess/index', '/application/clientDelivery/gameAppOpenAccess/index', NULL),
(17242586871995, 'route:gameAppPackage', '/clientDelivery/gameAppPackage', '/application/:applicationId/clientDelivery/gameAppPackage', '/clientDelivery/gameAppPackage/index', '/application/clientDelivery/gameAppPackage/index', NULL),
(47601258018755, 'route:gameAppRelease', '/clientDelivery/release', '/application/:applicationId/clientDelivery/release', NULL, NULL, NULL),
(6177381124164, 'route:gameAppResource', '/clientDelivery/resource', '/application/:applicationId/clientDelivery/resource', NULL, NULL, NULL),
(25875794380171, 'route:appRuntimeConfig', '/clientDelivery/runtimeConfig', '/application/:applicationId/clientDelivery/runtimeConfig', NULL, NULL, NULL),
(69814748469541, 'route:deviceManagement', '/clientDelivery/device', '/application/:applicationId/clientDelivery/device', NULL, NULL, NULL),
(17533733077424, 'route:appIntegrationConfig', '/clientDelivery/integrationConfig', '/application/:applicationId/clientDelivery/integrationConfig', NULL, NULL, NULL),
(6912491182138, 'route:gameLoginConfiguration', '/clientDelivery/gameLoginConfiguration', '/application/:applicationId/clientDelivery/gameLoginConfiguration', '/clientDelivery/gameLoginConfiguration/index', '/application/clientDelivery/gameLoginConfiguration/index', NULL),
(19119334674841, 'route:gamePaymentConfigEntity', '/clientDelivery/gamePaymentConfigEntity', '/application/:applicationId/clientDelivery/gamePaymentConfigEntity', '/clientDelivery/gamePaymentConfigEntity/index', '/application/clientDelivery/gamePaymentConfigEntity/index', NULL),
(47082050303710, 'route:advertisementCallbackConfigEntity', '/clientDelivery/advertisementCallbackConfigEntity', '/application/:applicationId/clientDelivery/advertisementCallbackConfigEntity', '/clientDelivery/advertisementCallbackConfigEntity/index', '/application/clientDelivery/advertisementCallbackConfigEntity/index', NULL),
(50483167034377, 'route:gameAdvertisementRewardEntity', '/clientDelivery/gameAdvertisementRewardEntity', '/application/:applicationId/clientDelivery/gameAdvertisementRewardEntity', '/clientDelivery/gameAdvertisementRewardEntity/index', '/application/clientDelivery/gameAdvertisementRewardEntity/index', NULL),
(63662335094702, 'route:clientApiConfig', '/clientDelivery/clientApiConfig', '/application/:applicationId/clientDelivery/clientApiConfig', NULL, NULL, NULL),
(4347168918661, 'route:clientApiPolicyEntity', '/clientDelivery/clientApiPolicyEntity', '/application/:applicationId/clientDelivery/clientApiPolicyEntity', '/clientDelivery/clientApiPolicyEntity/index', '/application/clientDelivery/clientApiPolicyEntity/index', NULL),
(2058602715756, 'route:gameLoginTicketKeyEntity', '/clientDelivery/gameLoginTicketKeyEntity', '/application/:applicationId/clientDelivery/gameLoginTicketKeyEntity', '/clientDelivery/gameLoginTicketKeyEntity/index', '/application/clientDelivery/gameLoginTicketKeyEntity/index', NULL),
(67493889531228, 'route:appSignatureKeyEntity', '/clientDelivery/appSignatureKeyEntity', '/application/:applicationId/clientDelivery/appSignatureKeyEntity', '/clientDelivery/appSignatureKeyEntity/index', '/application/clientDelivery/appSignatureKeyEntity/index', NULL),
(1499634086821, 'route:sessionKeyEntity', '/clientDelivery/sessionKeyEntity', '/application/:applicationId/clientDelivery/sessionKeyEntity', '/clientDelivery/sessionKeyEntity/index', '/application/clientDelivery/sessionKeyEntity/index', NULL),
(513382063509, 'route:player', '/playerCenter', '/application/:applicationId/playerCenter', 'Layout', 'Layout', NULL),
(62112030362911, 'route:gamePlayerEntity', '/playerCenter/gamePlayerEntity', '/application/:applicationId/playerCenter/gamePlayerEntity', '/playerCenter/gamePlayerEntity/index', '/application/playerCenter/gamePlayerEntity/index', NULL),
(52251414920660, 'route:gameUserEntity', '/playerCenter/gameUserEntity', '/application/:applicationId/playerCenter/gameUserEntity', '/playerCenter/gameUserEntity/index', '/application/playerCenter/gameUserEntity/index', NULL),
(51302970600511, 'route:gamePlayerOrder', '/commerceCenter/gamePlayerOrder', '/application/:applicationId/commerceCenter/gamePlayerOrder', '/commerceCenter/gamePlayerOrder/index', '/application/commerceCenter/gamePlayerOrder/index', NULL),
(12527830303101, 'route:gamePlayerOrderFulfillment', '/commerceCenter/gamePlayerOrderFulfillment', '/application/:applicationId/commerceCenter/gamePlayerOrderFulfillment', '/commerceCenter/gamePlayerOrderFulfillment/index', '/application/commerceCenter/gamePlayerOrderFulfillment/index', NULL),
(32357595008677, 'route:gameReportEntity', '/playerCenter/gameReportEntity', '/application/:applicationId/playerCenter/gameReportEntity', '/playerCenter/gameReportEntity/index', '/application/playerCenter/gameReportEntity/index', NULL),
(34056692535014, 'route:gamePenaltyEntity', '/playerCenter/gamePenaltyEntity', '/application/:applicationId/playerCenter/gamePenaltyEntity', '/playerCenter/gamePenaltyEntity/index', '/application/playerCenter/gamePenaltyEntity/index', NULL),
(67172717816529, 'route:gamePenaltyAppealEntity', '/playerCenter/gamePenaltyAppealEntity', '/application/:applicationId/playerCenter/gamePenaltyAppealEntity', '/playerCenter/gamePenaltyAppealEntity/index', '/application/playerCenter/gamePenaltyAppealEntity/index', NULL),
(28835751831327, 'route:antiCheatEventEntity', '/playerCenter/antiCheatEventEntity', '/application/:applicationId/playerCenter/antiCheatEventEntity', '/playerCenter/antiCheatEventEntity/index', '/application/playerCenter/antiCheatEventEntity/index', NULL),
(36222527635545, 'route:penaltyEnforcement', '/playerCenter/penaltyEnforcement', '/application/:applicationId/playerCenter/penaltyEnforcement', '/playerCenter/penaltyEnforcement/index', '/application/playerCenter/penaltyEnforcement/index', NULL),
(45824705716262, 'route:gameCommodityEntity', '/commerceCenter/gameCommodityEntity', '/application/:applicationId/commerceCenter/gameCommodityEntity', '/commerceCenter/gameCommodityEntity/index', '/application/commerceCenter/gameCommodityEntity/index', NULL),
(23485809055890, 'route:gameGoodsEntity', '/commerceCenter/gameGoodsEntity', '/application/:applicationId/commerceCenter/gameGoodsEntity', '/commerceCenter/gameGoodsEntity/index', '/application/commerceCenter/gameGoodsEntity/index', NULL),
(63504956513947, 'route:gameGoodsCatalogueEntity', '/commerceCenter/gameGoodsCatalogueEntity', '/application/:applicationId/commerceCenter/gameGoodsCatalogueEntity', '/commerceCenter/gameGoodsCatalogueEntity/index', '/application/commerceCenter/gameGoodsCatalogueEntity/index', NULL),
(62128834289877, 'route:gameAreaEntity', '/serverCenter/gameAreaEntity', '/application/:applicationId/serverCenter/gameAreaEntity', '/serverCenter/gameAreaEntity/index', '/application/serverCenter/gameAreaEntity/index', NULL),
(47799558883149, 'route:gameAreaClassifyEntity', '/serverCenter/gameAreaClassifyEntity', '/application/:applicationId/serverCenter/gameAreaClassifyEntity', '/serverCenter/gameAreaClassifyEntity/index', '/application/serverCenter/gameAreaClassifyEntity/index', NULL),
(21475651677441, 'route:gameDockerEntity', '/serverCenter/gameDockerTagEntity', '/application/:applicationId/serverCenter/gameDockerTagEntity', '/serverCenter/gameDockerTagEntity/index', '/application/serverCenter/gameDockerTagEntity/index', NULL),
(26817974167206, 'route:gameAreaProvision', '/serverCenter/gameAreaProvision', '/application/:applicationId/serverCenter/gameAreaProvision', '/serverCenter/gameAreaProvision/index', '/application/serverCenter/gameAreaProvision/index', NULL),
(69948028476077, 'route:gameRedeemCodeEntity', '/commerceCenter/gameRedeemCodeEntity', '/application/:applicationId/commerceCenter/gameRedeemCodeEntity', '/commerceCenter/gameRedeemCodeEntity/index', '/application/commerceCenter/gameRedeemCodeEntity/index', NULL),
(18627353128668, 'route:gameRedeemCodeChannelEntity', '/commerceCenter/gameRedeemCodeChannelEntity', '/application/:applicationId/commerceCenter/gameRedeemCodeChannelEntity', '/commerceCenter/gameRedeemCodeChannelEntity/index', '/application/commerceCenter/gameRedeemCodeChannelEntity/index', NULL),
(16701739969046, 'route:gameRedeemCodeUseRecordEntity', '/commerceCenter/gameRedeemCodeUseRecordEntity', '/application/:applicationId/commerceCenter/gameRedeemCodeUseRecordEntity', '/commerceCenter/gameRedeemCodeUseRecordEntity/index', '/application/commerceCenter/gameRedeemCodeUseRecordEntity/index', NULL),
(11115723314117, 'route:webShopItemManager', '/commerceCenter/webShop', '/application/:applicationId/commerceCenter/webShop', '/commerceCenter/webShop/index', '/application/commerceCenter/webShop/index', NULL),
(591143384068, 'route:webShopOrderManager', '/commerceCenter/webShopOrder', '/application/:applicationId/commerceCenter/webShopOrder', '/commerceCenter/webShopOrder/index', '/application/commerceCenter/webShopOrder/index', NULL),
(66833247939097, 'route:gameTimeJobEntity', '/system/gameTimeJobEntity', '/application/:applicationId/system/gameTimeJobEntity', '/system/gameTimeJobEntity/index', '/application/system/gameTimeJobEntity/index', NULL),
(41641804001465, 'route:gameAnnouncementEntity', '/noticeCenter/announcement/gameAnnouncementEntity', '/application/:applicationId/noticeCenter/announcement/gameAnnouncementEntity', '/noticeCenter/announcement/gameAnnouncementEntity/index', '/application/noticeCenter/announcement/gameAnnouncementEntity/index', NULL),
(23694389700777, 'route:gameBannerAnnouncementEntity', '/noticeCenter/announcement/gameBannerAnnouncementEntity', '/application/:applicationId/noticeCenter/announcement/gameBannerAnnouncementEntity', '/noticeCenter/announcement/gameBannerAnnouncementEntity/index', '/application/noticeCenter/announcement/gameBannerAnnouncementEntity/index', NULL),
(53882483235108, 'route:announcement', '/noticeCenter/announcement', '/application/:applicationId/noticeCenter/announcement', NULL, NULL, NULL),
(7985697226270, 'route:mail', '/noticeCenter/mail', '/application/:applicationId/noticeCenter/mail', NULL, NULL, NULL),
(52221714704816, 'route:gameMailEntity', '/noticeCenter/mail/gameMailEntity', '/application/:applicationId/noticeCenter/mail/gameMailEntity', '/noticeCenter/mail/gameMailEntity/index', '/application/noticeCenter/mail/gameMailEntity/index', NULL),
(52825878323082, 'route:gameMailTemplateEntity', '/noticeCenter/mail/gameMailTemplateEntity', '/application/:applicationId/noticeCenter/mail/gameMailTemplateEntity', '/noticeCenter/mail/gameMailTemplateEntity/index', '/application/noticeCenter/mail/gameMailTemplateEntity/index', NULL),
(66512332321277, 'route:gameMailTemplateCategoryEntity', '/noticeCenter/mail/gameMailTemplateCategoryEntity', '/application/:applicationId/noticeCenter/mail/gameMailTemplateCategoryEntity', '/noticeCenter/mail/gameMailTemplateCategoryEntity/index', '/application/noticeCenter/mail/gameMailTemplateCategoryEntity/index', NULL),
(56936314317217, 'route:mailCampaign', '/noticeCenter/mail/mailCampaignEntity', '/application/:applicationId/noticeCenter/mail/mailCampaignEntity', '/noticeCenter/mail/mailCampaignEntity/index', '/application/noticeCenter/mail/mailCampaignEntity/index', NULL),
(53907577438462, 'route:rewardTemplate', '/noticeCenter/reward', '/application/:applicationId/noticeCenter/reward', NULL, NULL, NULL),
(34366114757183, 'route:gameRewardTemplateGroupEntity', '/noticeCenter/reward/gameRewardTemplateGroupEntity', '/application/:applicationId/noticeCenter/reward/gameRewardTemplateGroupEntity', '/noticeCenter/reward/gameRewardTemplateGroupEntity/index', '/application/noticeCenter/reward/gameRewardTemplateGroupEntity/index', NULL),
(28609469717013, 'route:gameRewardTemplateEntity', '/noticeCenter/reward/gameRewardTemplateEntity', '/application/:applicationId/noticeCenter/reward/gameRewardTemplateEntity', '/noticeCenter/reward/gameRewardTemplateEntity/index', '/application/noticeCenter/reward/gameRewardTemplateEntity/index', NULL),
(14458726547506, 'route:messageAudit', '/gmCenter/messageAudit', '/application/:applicationId/gmCenter/messageAudit', '/gmCenter/messageAudit/index', '/application/gmCenter/messageAudit/index', NULL),
(51343422385916, 'route:reportCase', '/gmCenter/reportCase', '/application/:applicationId/gmCenter/reportCase', '/gmCenter/reportCase/index', '/application/gmCenter/reportCase/index', NULL),
(24186075643934, 'route:onlinePlayerSegment', '/gmCenter/onlinePlayerSegment', '/application/:applicationId/gmCenter/onlinePlayerSegment', '/gmCenter/onlinePlayerSegment/index', '/application/gmCenter/onlinePlayerSegment/index', NULL),
(35969693832094, 'route:onlineConfigRollout', '/gmCenter/onlineConfigRollout', '/application/:applicationId/gmCenter/onlineConfigRollout', '/gmCenter/onlineConfigRollout/index', '/application/gmCenter/onlineConfigRollout/index', NULL),
(55211806926954, 'route:onlineWalletLedger', '/gmCenter/walletLedger', '/application/:applicationId/gmCenter/walletLedger', '/gmCenter/walletLedger/index', '/application/gmCenter/walletLedger/index', NULL),
(64394288916159, 'route:onlineTransactionDetail', '/gmCenter/transactionDetail', '/application/:applicationId/gmCenter/transactionDetail', '/gmCenter/transactionDetail/index', '/application/gmCenter/transactionDetail/index', NULL),
(7105051282921, 'route:onlineAssetAudit', '/gmCenter/assetAudit', '/application/:applicationId/gmCenter/assetAudit', '/gmCenter/assetAudit/index', '/application/gmCenter/assetAudit/index', NULL),
(302615710468, 'route:onlineDashboard', '/gmCenter/onlineDashboard', '/application/:applicationId/gmCenter/onlineDashboard', '/gmCenter/onlineDashboard/index', '/application/gmCenter/onlineDashboard/index', NULL),
(13565634199609, 'route:onlinePlayerTimeline', '/gmCenter/onlinePlayerTimeline', '/application/:applicationId/gmCenter/onlinePlayerTimeline', '/gmCenter/onlinePlayerTimeline/index', '/application/gmCenter/onlinePlayerTimeline/index', NULL),
(24723436918864, 'route:onlineAuditSearch', '/gmCenter/onlineAuditSearch', '/application/:applicationId/gmCenter/onlineAuditSearch', '/gmCenter/onlineAuditSearch/index', '/application/gmCenter/onlineAuditSearch/index', NULL),
(32173761637129, 'route:controlledOperation', '/gmCenter/controlledOperation', '/application/:applicationId/gmCenter/controlledOperation', '/gmCenter/controlledOperation/index', '/application/gmCenter/controlledOperation/index', NULL),
(54507284103365, 'route:onlineMatchQueueOverview', '/gmCenter/matchQueueOverview', '/application/:applicationId/gmCenter/matchQueueOverview', '/gmCenter/matchQueueOverview/index', '/application/gmCenter/matchQueueOverview/index', NULL),
(56626145282552, 'route:onlineMatchFailureReason', '/gmCenter/matchFailureReason', '/application/:applicationId/gmCenter/matchFailureReason', '/gmCenter/matchFailureReason/index', '/application/gmCenter/matchFailureReason/index', NULL),
(43372229352493, 'route:onlineMatchAbnormalTicket', '/gmCenter/matchAbnormalTicket', '/application/:applicationId/gmCenter/matchAbnormalTicket', '/gmCenter/matchAbnormalTicket/index', '/application/gmCenter/matchAbnormalTicket/index', NULL),
(42657239175838, 'route:gameAreaMerge', '/serverCenter/gameAreaMerge', '/application/:applicationId/serverCenter/gameAreaMerge', '/serverCenter/gameAreaMerge/index', '/application/serverCenter/gameAreaMerge/index', NULL),
(68675641077968, 'route:applicationManagement', '/system/applications', '/platform/system/applications', '/system/application/index', '/platform/system/application/index', NULL),
(4302932509247, 'route:applicationMembers', '/system/applicationMembers', '/application/:applicationId/system/applicationMembers', '/system/application/member', '/application/system/applicationMember/index', NULL),
(12578028669889, 'route:applicationAudit', '/audit/application', '/application/:applicationId/audit/application', '/audit/application/index', '/application/audit/application/index', NULL),
(37621020411457, 'route:globalAudit', '/audit/global', '/platform/audit/global', '/audit/global/index', '/platform/audit/global/index', NULL);
DO $migration$
DECLARE conflicts text;
BEGIN
    SELECT string_agg(concat_ws(' ', menu.id, menu.key, menu.path, menu.component, menu.redirect), E'\n')
      INTO conflicts
      FROM global_menu_entity menu
      LEFT JOIN menu_routes routes ON routes.id = menu.id AND routes.key = menu.key
     WHERE menu.is_deleted IS NOT TRUE AND
        ((routes.id IS NULL AND (nullif(menu.path, '') IS NOT NULL OR nullif(menu.component, '') IS NOT NULL))
         OR (routes.id IS NOT NULL AND
             ((menu.path, menu.component) IS DISTINCT FROM (routes.previous_path, routes.previous_component)
              AND (menu.path, menu.component) IS DISTINCT FROM (routes.updated_path, routes.updated_component)
              OR menu.redirect IS DISTINCT FROM routes.expected_redirect)));
    IF conflicts IS NOT NULL THEN
        RAISE EXCEPTION '发现未知或自定义菜单，请先核对 %', conflicts;
    END IF;
END $migration$;
UPDATE global_menu_entity menu
   SET path = CASE WHEN :'rollback'::boolean THEN routes.previous_path ELSE routes.updated_path END,
       component = CASE WHEN :'rollback'::boolean THEN routes.previous_component ELSE routes.updated_component END
  FROM menu_routes routes
 WHERE menu.id = routes.id AND menu.key = routes.key AND menu.is_deleted IS NOT TRUE
   AND menu.path IS DISTINCT FROM CASE WHEN :'rollback'::boolean THEN routes.previous_path ELSE routes.updated_path END
RETURNING menu.id, menu.key, menu.path, menu.component;
COMMIT;
