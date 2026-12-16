using System.Reflection;
using Microsoft.AspNetCore.Mvc;

namespace DeclarationInspection;

/// <summary>用普通声明检查槽、参数、映射与动作可见性。</summary>
/// <remarks>Exercises declaration classification independently of business services.</remarks>
internal static class Samples
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, Inherited = true)]
    private sealed class LabelAttribute(int value) : Attribute
    {
        internal int Value { get; } = value;
        public string? Note { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    private sealed class LocalAttribute : Attribute;

    private class Root<T>
    {
        [Label(1), Local] public virtual void Apply(T input) { }
    }

    private sealed class Direct : Root<int>;
    private class Middle : Root<int> { [Label(1)] public override void Apply(int input) { } }
    private sealed class Leaf : Middle { public override void Apply(int input) { } }
    private sealed class Different : Root<int> { [Label(2)] public override void Apply(int input) { } }
    private class ChangedMiddle : Root<int> { [Label(2)] public override void Apply(int input) { } }
    private sealed class ChangedBack : ChangedMiddle { [Label(1)] public override void Apply(int input) { } }
    private sealed class Named : Root<int> { [Label(1, Note = "x")] public override void Apply(int input) { } }
    private sealed class Overload : Root<int> { [Label(1)] public void Apply(string input) { } }
    private sealed class Hidden : Root<int> { [Label(1)] public new void Apply(int input) { } }
    [Label(2)] private class ClassRoot : Root<int>;
    [Label(3)] private sealed class ClassDifference : ClassRoot;
    [Label(2)] private sealed class ClassRepeat : ClassRoot;
    private interface IFirst { [HttpPost("select")] void Apply(int input); }
    private interface ISecond { void Apply(int input); }
    private sealed class Both : Root<int>, IFirst, ISecond;
    private sealed class Split : IFirst, ISecond
    {
        public void Apply(int input) { }
        void ISecond.Apply(int input) { }
    }
    private sealed class Unpublished : Root<int> { [NonAction, Label(1)] public override void Apply(int input) { } }

    internal static void Run(string output)
    {
        var passed = new List<string> { "样例\t结果" };
        Check("直接继承闭合泛型，只有一份方法声明", Inspect(typeof(Direct)).Category == Declarations.Retain &&
            Members.Chain(Method(typeof(Direct))).Count() == 1);
        Check("实际覆写重申，来源分别定位", Inspect(typeof(Middle)).Pairs.Count == 1);
        Check("中间覆写，实际叶成员没有再次声明", Inspect(typeof(Leaf)).Pairs.Count == 1 &&
            Members.Chain(Method(typeof(Leaf))).Count() == 3);
        Check("构造参数不同", Inspect(typeof(Different)).Category == Declarations.Retain && Inspect(typeof(Different)).Reason.Contains("参数不同"));
        Check("命名参数不同", Inspect(typeof(Named)).Pairs.Count == 0);
        Check("上游同值但中间参数不同，不能跨越中间覆写判重", Inspect(typeof(ChangedBack)).Pairs.Count == 0);
        Check("同名重载独立槽", Inspect(typeof(Overload), typeof(string)).Category == Declarations.Retain &&
            Members.Chain(Method(typeof(Overload), typeof(string))).Count() == 1);
        Check("隐藏成员独立槽", Inspect(typeof(Hidden)).Category == Declarations.Retain &&
            Members.Chain(Method(typeof(Hidden))).Count() == 1);
        Check("类级参数差异与同名方法级声明分别计算", Inspect(typeof(ClassDifference)).Reason.Contains("参数不同") &&
            Inspect(typeof(ClassDifference)).Pairs.Count == 0);
        Check("同一类层次重申", Inspect(typeof(ClassRepeat)).Pairs.Single().Level == "class");
        Check("多接口映到同一目标，结果不确定", Inspect(typeof(Both)).Category == Declarations.Unknown &&
            Members.Contracts(typeof(Both), Method(typeof(Both))).Length == 2);
        var split = Method(typeof(Split));
        var contracts = Members.Contracts(typeof(Split), split);
        Check("显式接口实现与同名公开实现映射不同", contracts.Single().DeclaringType == typeof(IFirst) &&
            Inventory.Family(typeof(Split), split, contracts) == "标准路由的真实接口实现" &&
            Inventory.Independent(typeof(Split)).Count() == 1);
        Check("未公开的动作从独立枚举排除", !Inventory.PublicAction(Method(typeof(Unpublished))) &&
            !Inventory.Independent(typeof(Unpublished)).Any());
        Check("禁止继承的特性不进入有效集", Inspect(typeof(Leaf)).Declarations.Single(d => d.Attribute == typeof(LocalAttribute).FullName).State == "not-inherited");
        Check("缺失来源不能进入候选", Declarations.Inspect(typeof(Middle), Method(typeof(Middle)), [], [typeof(LabelAttribute)], (_, _) => null).Category == Declarations.Unknown);
        File.WriteAllLines(Path.Combine(output, "samples.tsv"), passed);
        Console.WriteLine($"隔离分类样例通过 {passed.Count - 1} 项");

        void Check(string title, bool condition)
        {
            if (!condition) throw new InvalidOperationException("样例失败：" + title);
            passed.Add(title + "\tPASS");
        }
    }

    private static MethodInfo Method(Type service, Type? parameter = null) =>
        service.GetMethod("Apply", [parameter ?? typeof(int)])!;

    private static Finding Inspect(Type service, Type? parameter = null)
    {
        var method = Method(service, parameter);
        return Declarations.Inspect(service, method, Members.Contracts(service, method), [typeof(LabelAttribute), typeof(LocalAttribute)],
            (owner, type) => $"{owner.DeclaringType ?? owner}:{owner.MetadataToken}:{type}");
    }
}
