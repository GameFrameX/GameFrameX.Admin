namespace GameFrameX.Core.Exceptions;

/// <summary>使用已登记的模块错误码创建业务异常。</summary>
public static class BusinessError
{
    public static BusinessException Oh(global::System.Enum code)
    {
        return new BusinessException(code);
    }
}
