namespace GameFrameX.Application.ClientDelivery.Security.KeyRing;

public interface IKeyReveal
{
    long Id { get; set; }
    string Kid { get; set; }
    long? NotBeforeTime { get; set; }
    long? ExpireTime { get; set; }
    string Secret { get; set; }
}
