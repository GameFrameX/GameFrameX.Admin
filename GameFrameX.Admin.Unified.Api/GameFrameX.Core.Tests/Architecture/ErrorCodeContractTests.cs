using GameFrameX.Core.DependencyInjection;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Reflection;
using System.Text.RegularExpressions;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Localization.Errors;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>验证错误码、号段自动注册、双语文案和出站契约。</summary>
public sealed class ErrorCodeContractTests
{
    private static string RepositoryRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find GameFrameX.Admin.Unified.slnx.");
        }
    }

    private static List<Type> ErrorCodeEnums => ProjectTypeCatalog.EffectiveTypes
        .Where(type => type.IsEnum && type.IsDefined(typeof(ErrorSegmentAttribute)))
        .OrderBy(type => type.Name, StringComparer.Ordinal)
        .ToList();

    [Fact]
    public void ErrorTextMembers_RequireSegmentDeclaration()
    {
        var missing = ProjectTypeCatalog.EffectiveTypes
            .Where(type => type.IsEnum && type.Assembly != typeof(ErrorCodeContractTests).Assembly)
            .Where(type => !type.IsDefined(typeof(ErrorSegmentAttribute)))
            .Where(type => type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Any(field => field.IsDefined(typeof(ErrorTextAttribute))));
        Assert.Empty(missing);
    }

    /// <summary>
    /// 错误码成员描述（枚举类型 + 成员名 + 数值；嵌套类型遵守 one-type-per-file 例外）。
    /// </summary>
    private sealed class ErrorCodeMember
    {
        public ErrorCodeMember(Type enumType, string member, int value)
        {
            EnumType = enumType;
            Member = member;
            Value = value;
        }

        public Type EnumType { get; }

        public string Member { get; }

        public int Value { get; }
    }

    private static List<ErrorCodeMember> AllMembers()
    {
        var members = new List<ErrorCodeMember>();
        foreach (var enumType in ErrorCodeEnums)
        {
            foreach (var value in global::System.Enum.GetValues(enumType).Cast<object>())
            {
                members.Add(new ErrorCodeMember(enumType, value.ToString() ?? string.Empty, Convert.ToInt32(value, CultureInfo.InvariantCulture)));
            }
        }

        return members;
    }

    // ：全局数值唯一；0 保留给信封成功码；取值域为 8 位（10000000-99999999）。
    [Fact]
    public void AllErrorCodes_AreGloballyUnique_AndZeroReserved()
    {
        var members = AllMembers();
        Assert.NotEmpty(members);

        var duplicates = members.GroupBy(m => m.Value).Where(g => g.Count() > 1).ToList();
        Assert.True(duplicates.Count == 0,
                    "跨模块错误码数值重复：\n" + string.Join("\n", duplicates.Select(g =>
                                                                              $"{g.Key} <- {string.Join(", ", g.Select(m => $"{m.EnumType.Name}.{m.Member}"))}")));

        foreach (var member in members)
        {
            Assert.NotEqual(0, member.Value);
            Assert.InRange(member.Value, 10000000, 99999999);
        }
    }

    [Fact]
    public void EveryMember_SegmentIsRegistered_AndMatchesModuleEnum()
    {
        var declared = new List<int>();
        foreach (var type in ErrorCodeEnums)
        {
            var attributes = type.GetCustomAttributes<ErrorSegmentAttribute>().ToArray();
            Assert.NotEmpty(attributes);
            foreach (var attribute in attributes)
            {
                declared.Add(attribute.Segment);
                var entry = ErrorSegmentRegistry.Find(attribute.Segment);
                Assert.NotNull(entry);
                Assert.Equal(type, entry.EnumType);
                Assert.Equal(attribute.Module, entry.Module);
                Assert.Equal(attribute.Description, entry.Description);
                Assert.Equal((int)entry.Domain, entry.Segment / 100 is 4 or 5 ? 3 : entry.Segment / 100);
            }
        }

        Assert.Equal(declared.Order(), ErrorSegmentRegistry.Segments.Keys.Order());
        foreach (var member in AllMembers())
        {
            Assert.Equal(member.EnumType, ErrorSegmentRegistry.Find(member.Value / 100000)?.EnumType);
        }
    }

    [Fact]
    public void OnlineSegments_HaveDistinctModules()
    {
        var online = ErrorSegmentRegistry.Segments.Values.Where(entry => entry.EnumType == typeof(OnlineErrorCode)).ToArray();
        Assert.Equal(Enumerable.Range(320, 8), online.Select(entry => entry.Segment).Order());
        Assert.Equal(8, online.Select(entry => entry.Module).Distinct().Count());
    }

    [Fact]
    public void ReservedSegments_AreNotRegistered()
    {
        var reserved = global::System.Enum.GetValues<ReservedErrorSegment>().Select(value => (int)value).ToArray();
        Assert.Equal(new[] { 101, 303, 304, 306, 307, 308, 309, 315, 316 }, reserved);
        Assert.All(reserved, segment => Assert.Null(ErrorSegmentRegistry.Find(segment)));
    }

    [Theory]
    [InlineData(101, "预留或退役")]
    [InlineData(306, "预留或退役")]
    [InlineData(800, "允许的业务号段")]
    [InlineData(200, "本枚举声明号段")]
    public void Registration_RejectsInvalidSegment(int segment, string reason)
    {
        AssertInvalidDeclaration(typeof(SystemErrorCode), reason, new ErrorSegmentAttribute(segment, "Test", "测试"));
    }

    [Fact]
    public void Registration_RejectsInvalidMetadata()
    {
        var attribute = new ErrorSegmentAttribute(100, "Test", "测试");
        AssertInvalidDeclaration(typeof(SystemErrorCode), "重复登记", attribute, attribute);
        AssertInvalidDeclaration(typeof(SystemErrorCode), "缺少模块名或说明", new ErrorSegmentAttribute(100, "Test", " "));
        AssertInvalidDeclaration(typeof(SystemErrorCode), "缺少模块名或说明", new ErrorSegmentAttribute(100, " ", "测试"));
    }

    [Theory]
    [InlineData(typeof(InvalidUnderlyingType), "int 枚举")]
    [InlineData(typeof(ZeroValue), "八位数字")]
    [InlineData(typeof(MissingText), "缺少中英文")]
    [InlineData(typeof(EmptyText), "缺少中英文")]
    [InlineData(typeof(DuplicateValue), "重复使用错误码")]
    public void Registration_RejectsInvalidMembers(Type type, string reason)
    {
        AssertInvalidDeclaration(type, reason, new ErrorSegmentAttribute(100, "Test", "测试"));
    }

    private static void AssertInvalidDeclaration(Type type, string reason, params ErrorSegmentAttribute[] attributes)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ErrorSegmentRegistry.Build(new[] { (type, attributes) }));
        Assert.Contains(reason, exception.Message);
    }

    private enum InvalidUnderlyingType : long { Invalid = 10000001 }

    private enum ZeroValue { Invalid = 0 }

    private enum MissingText { Invalid = 10000001 }

    private enum EmptyText
    {
        [ErrorText("中文", " ")]
        Invalid = 10000001,
    }

    private enum DuplicateValue
    {
        [ErrorText("第一项", "First")]
        First = 10000001,

        [ErrorText("第二项", "Second")]
        Second = 10000001,
    }

    // L1：全部枚举成员挂载非空 [ErrorText]（中英双语文案声明即数据，杜绝枚举与外部码表两处事实漂移）。
    [Fact]
    public void EveryMember_HasNonEmptyErrorText()
    {
        var problems = new List<string>();
        foreach (var member in AllMembers())
        {
            var field = member.EnumType.GetField(member.Member);
            var text = field?.GetCustomAttribute<ErrorTextAttribute>();
            if (text is null)
            {
                problems.Add($"{member.EnumType.Name}.{member.Member}={member.Value}：缺少 [ErrorText] 中英双语文案");
            }
            else { if (string.IsNullOrWhiteSpace(text.ZhCN) || string.IsNullOrWhiteSpace(text.EnUS))
            {
                problems.Add($"{member.EnumType.Name}.{member.Member}={member.Value}：[ErrorText] 中文或英文文案为空");
            } }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // ：源码扫描禁 (XxxErrorCode)数字 强转字面量（魔法数字护栏；旧三 host ResultCode 强转已随 切换消灭，不在本断言范围）。
    [Fact]
    public void SourceCode_HasNoErrorCodeCastLiterals()
    {
        var pattern = new Regex(@"\(\s*[A-Za-z]+ErrorCode\s*\)\s*-?\d");
        var violations = new List<string>();

        foreach (var file in Directory.EnumerateFiles(RepositoryRoot, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace(Path.DirectorySeparatorChar, '/');
            if (normalized.Contains("/bin/") || normalized.Contains("/obj/") ||
                normalized.Contains("/.menu-test/") || normalized.EndsWith("ErrorCodeContractTests.cs", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var line in File.ReadAllLines(file))
            {
                if (pattern.IsMatch(line))
                {
                    violations.Add($"{normalized}: {line.Trim()}");
                }
            }
        }

        Assert.True(violations.Count == 0, "发现 (XxxErrorCode)数字 强转字面量（禁止魔法数字，须直接引用枚举成员）：\n" + string.Join("\n", violations));
    }

    // R1：旧三 host 错误码枚举防回潮——旧文件不得复现，全仓不得残留旧引用。
    [Fact]
    public void LegacyHostResultCodeEnums_DoNotExist()
    {
        string[] legacyFiles =
        {
            "GameFrameX.Client.Api/Result/ResultCode.cs",
            "GameFrameX.Hub.Api/Result/ResultCode.cs",
            "GameFrameX.Game.Api/Result/ResultCode.cs",
            // ：Admin 旧 D 码体系三文件防回潮
            "GameFrameX.Core.Enum/ErrorCodeEnum.cs",
            "GameFrameX.Core.Enum/ErrorCodeTypeAttribute.cs",
            "GameFrameX.Core.Enum/ErrorCodeItemMetadataAttribute.cs",
        };

        foreach (var relative in legacyFiles)
        {
            Assert.False(File.Exists(Path.Combine(RepositoryRoot, relative)), $"旧三 host 错误码枚举文件不得复现：{relative}（C264 已切换为 Core 模块 enum）");
        }

        // 全仓不得残留旧引用：using（含别名）或裸 ResultCode 成员引用（排除本测试文件自身与 bin/obj）
        var usingPattern = new Regex(@"using\s+(?:\w+\s*=\s*)?GameFrameX\.(?:Client|Hub|Game)\.Api\.Result\s*;");
        var memberPattern = new Regex(@"\b(?:Client|Hub)?ResultCode\.");
        // ：Admin 旧 D 码体系标识符（枚举/特性/出站 string 方法）全仓防回潮
        var adminLegacyPattern = new Regex(@"\b(?:ErrorCodeEnum|ErrorCodeTypeAttribute|ErrorCodeItemMetadataAttribute|ErrorCodeToString|ResolveErrorCode)\b");
        var violations = new List<string>();

        foreach (var file in Directory.EnumerateFiles(RepositoryRoot, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace(Path.DirectorySeparatorChar, '/');
            if (normalized.Contains("/bin/") || normalized.Contains("/obj/") ||
                normalized.Contains("/.menu-test/") || normalized.EndsWith("ErrorCodeContractTests.cs", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var line in File.ReadAllLines(file))
            {
                if (usingPattern.IsMatch(line) || memberPattern.IsMatch(line) || adminLegacyPattern.IsMatch(line))
                {
                    violations.Add($"{normalized}: {line.Trim()}");
                }
            }
        }

        Assert.True(violations.Count == 0, "发现旧错误码体系残留引用（C264 三 host ResultCode / C265 Admin ErrorCodeEnum 系已统一为 Core 模块 enum）：\n" + string.Join("\n", violations));
    }

    // E1：码表导出——每次测试运行把全部枚举成员的 [ErrorText] 双语文案合成仓库根 error-codes.json（数字 + 中英），
    // 供前端 locale与 Unity 客户端消费；产物与 ErrorTextAttribute 单一事实来源天然同源（同一张表序列化落盘）。
    [Fact]
    public void Export_ErrorCodesJson_InSyncWithErrorTextAttributes()
    {
        var zh = ErrorLocalizer.GetCultureTable(ErrorLocalizer.DefaultCulture);
        var en = ErrorLocalizer.GetCultureTable(ErrorLocalizer.EnglishCulture);

        // 双表同源于同一 ErrorText 集合（条目数一致为导出输入自洽的最小断言）
        Assert.NotEmpty(zh);
        var declaredCodes = AllMembers().Select(member => member.Value.ToString(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal);
        Assert.Equal(declaredCodes, zh.Keys.Order(StringComparer.Ordinal));
        Assert.All(zh.Keys, code => Assert.Matches("^[1-9][0-9]{7}$", code));
        Assert.Equal(zh.Count, en.Count);
        Assert.True(zh.Keys.All(k => en.ContainsKey(k)));

        var export = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var pair in zh)
        {
            export[pair.Key] = new Dictionary<string, string>
            {
                [ErrorLocalizer.DefaultCulture] = pair.Value,
                [ErrorLocalizer.EnglishCulture] = en[pair.Key],
            };
        }

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var json = JsonSerializer.Serialize(export, options);
        File.WriteAllText(Path.Combine(RepositoryRoot, "error-codes.json"), json + Environment.NewLine);

        Assert.Equal(zh.Count, export.Count);
        Assert.NotEmpty(export);
    }

    [Fact]
    public void TransportErrorCodes_UseRegisteredSegmentAndLocalizedMessages()
    {
        var values = global::System.Enum.GetValues<TransportErrorCode>();
        Assert.Equal(20300001, (int)TransportErrorCode.SignatureInvalid);
        Assert.Equal(20300002, (int)TransportErrorCode.SigningKeyUnknown);
        Assert.Equal(20300003, (int)TransportErrorCode.SigningKeyInactive);
        Assert.Equal(20300004, (int)TransportErrorCode.EnvelopeKeyUnknown);
        Assert.Equal(20300005, (int)TransportErrorCode.SessionKeyInactive);
        Assert.Equal(20300006, (int)TransportErrorCode.DecryptionFailed);
        foreach (var value in values)
        {
            Assert.NotEqual(ErrorLocalizer.Localize((int)value, "zh-CN"), ErrorLocalizer.Localize((int)value, "en-US"));
        }
    }

    // 框架行为：Enum 构造 message 缺省走 ErrorLocalizer（默认中文；请求语言英文走 en-US），Code 出站数值。
    [Fact]
    public void BusinessException_EnumConstructor_ResolvesLocalizedMessageAndCode()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(ErrorLocalizer.DefaultCulture);
            var zhException = new BusinessException(AccountErrorCode.AccountOrPasswordError);
            Assert.Equal(60100001, zhException.Code);
            Assert.Equal("账号或密码错误", zhException.Message);
            Assert.Equal(AccountErrorCode.AccountOrPasswordError, Assert.IsType<AccountErrorCode>(zhException.ErrorCode));

            CultureInfo.CurrentUICulture = new CultureInfo(ErrorLocalizer.EnglishCulture);
            var enException = new BusinessException(AuthErrorCode.SignatureVerifyFailed);
            Assert.Equal(20100005, enException.Code);
            Assert.Equal("Signature verification failed", enException.Message);

        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
