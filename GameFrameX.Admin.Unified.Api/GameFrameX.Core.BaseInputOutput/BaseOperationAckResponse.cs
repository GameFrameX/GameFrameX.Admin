namespace GameFrameX.Core.BaseInputOutput;

/// <summary>
/// 操作确认输出参数。用于成功无业务数据的端点（回调 ack、写操作确认等）：
/// 成功确认由信封 code==0 承载。显式返回实例时 data 为 {}，仅用作泛型声明时 data 为 null。
/// </summary>
public class BaseOperationAckResponse
{
}