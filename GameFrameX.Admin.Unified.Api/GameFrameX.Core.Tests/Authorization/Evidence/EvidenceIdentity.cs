namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 合成身份的逻辑名。账号、角色与应用通过正式接口创建，口令只保存在证据目录之外的秘密文件中。
/// </summary>
public enum EvidenceIdentity
{
    Anonymous,
    SuperAdministrator,
    FirstInstallAdministrator,
    PlatformOperator,
    ApplicationReaderA,
    ApplicationDetailA,
    ApplicationPublisherB,
    ZeroGrant,
}
