namespace GameFrameX.Entity.Business.Game;

/// <summary>管理端两类密钥共用的持久化字段。</summary>
public interface IKeyRingEntity
{
    long ApplicationId { get; set; }
    string Kid { get; set; }
    string Secret { get; set; }
    long? NotBeforeTime { get; set; }
    long? ExpireTime { get; set; }
    long? RotatedTime { get; set; }
    string Remark { get; set; }
}
