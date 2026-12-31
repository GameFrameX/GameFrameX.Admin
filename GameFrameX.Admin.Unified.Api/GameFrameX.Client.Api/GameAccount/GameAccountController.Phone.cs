using GameFrameX.Client.Api.GameAccount.Dto;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 绑定手机号（D-29：手机号为可解绑绑定项；AccessToken 鉴权，无短信通道故不做验证码校验）
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> BindPhone([FromBody] GameAccountBindPhoneRequest input)
    {
        return BindAsync(account => account.Phone == input.Phone, account => account.Phone = input.Phone,
            account => new { account.Phone }, AccountErrorCode.AccountPhoneByOtherUser);
    }
}
