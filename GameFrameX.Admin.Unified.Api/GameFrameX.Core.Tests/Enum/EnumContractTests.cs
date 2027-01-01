using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.Enum;

public class EnumContractTests
{
    private static readonly JsonSerializerOptions StringEnumOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    // 逐项固定已写入数据库和数字协议的值，允许新成员使用尚未分配的编号。
    [Theory]
    [InlineData(GamePlayerOrderStatusEnum.Unpaid, 1)]
    [InlineData(GamePlayerOrderStatusEnum.NotShipped, 2)]
    [InlineData(GamePlayerOrderStatusEnum.Shipped, 3)]
    [InlineData(GamePlayerOrderStatusEnum.InitiateRefund, 4)]
    [InlineData(GamePlayerOrderStatusEnum.RefundRefused, 5)]
    [InlineData(GamePlayerOrderStatusEnum.RefundAgreement, 6)]
    [InlineData(GamePlayerOrderStatusEnum.Refunded, 7)]
    [InlineData(GamePlayerOrderStatusEnum.Completed, 8)]
    [InlineData(GamePlayerOrderStatusEnum.Voided, 9)]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Pending, 1)]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Success, 2)]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Voided, 4)]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, 5)]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.InFlight, 7)]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Review, 8)]
    [InlineData(GamePlayerOrderFulfillmentTypeEnum.Purchase, 1)]
    [InlineData(GamePlayerOrderFulfillmentTypeEnum.Refund, 2)]
    [InlineData(GamePlayerOrderFulfillmentTypeEnum.Compensate, 3)]
    [InlineData(AntiCheatTargetTypeEnum.Account, 1)]
    [InlineData(AntiCheatTargetTypeEnum.Player, 2)]
    [InlineData(AntiCheatTargetTypeEnum.Device, 3)]
    [InlineData(AntiCheatTargetTypeEnum.Ip, 4)]
    [InlineData(PenaltyTargetTypeEnum.Account, 1)]
    [InlineData(PenaltyTargetTypeEnum.Player, 2)]
    [InlineData(PenaltyTargetTypeEnum.Device, 3)]
    [InlineData(PenaltyTargetTypeEnum.Ip, 4)]
    public void PersistedEnumValues_KeepAssignedNumbers(global::System.Enum member, int expected)
    {
        Assert.Equal(expected, Convert.ToInt32(member, CultureInfo.InvariantCulture));
        Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), JsonSerializer.Serialize(member, member.GetType()));
        Assert.Single(global::System.Enum.GetValues(member.GetType()).Cast<global::System.Enum>(), value => value.Equals(member));
    }

    [Theory]
    [InlineData(3)] // 已移除的 Failed
    [InlineData(6)] // 已移除的 GrantConfirmed
    public void FulfillmentStatus_DoesNotReuseRetiredNumbers(int retiredNumber)
    {
        Assert.False(global::System.Enum.IsDefined(typeof(GamePlayerOrderFulfillmentStatusEnum), retiredNumber));
    }

    [Fact]
    public void PublicEnumMembers_HaveStableJsonSerializationForms()
    {
        foreach (var enumType in GetPublicEnumTypes())
        {
            foreach (var field in GetEnumFields(enumType))
            {
                var value = field.GetValue(null);
                var numericValue = Convert.ToInt64(value, CultureInfo.InvariantCulture);

                Assert.Equal(
                    numericValue.ToString(CultureInfo.InvariantCulture),
                    JsonSerializer.Serialize(value, enumType));
                Assert.Equal(
                    JsonSerializer.Serialize(field.Name),
                    JsonSerializer.Serialize(value, enumType, StringEnumOptions));
            }
        }
    }

    private static IEnumerable<Type> GetPublicEnumTypes()
    {
        return typeof(AccountTypeEnum).Assembly
            .GetExportedTypes()
            .Where(type => type.IsEnum)
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    private static IEnumerable<FieldInfo> GetEnumFields(Type enumType)
    {
        return enumType
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .OrderBy(field => field.Name, StringComparer.Ordinal);
    }
}