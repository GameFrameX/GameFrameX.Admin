using System.Reflection;
using System.Text.Json;
using GameFrameX.Core.Authorization;
using DeclarationInspection.Fixtures;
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
    private class ReadRoot { [ApplicationReadAction] public virtual void Apply(int input) { } }
    private sealed class ReadRepeat : ReadRoot { [ApplicationReadAction] public override void Apply(int input) { } }
    private sealed class MixedLeaf : ReadRoot { [MixedScoped] public override void Apply(int input) { } }
    private sealed class MixedRepeat : ReadRoot { [MixedScoped, ApplicationReadAction] public override void Apply(int input) { } }
    private sealed class MixedDirect { [MixedScoped, ApplicationReadAction] public void Apply(int input) { } }
    private class Outer<T> { internal class Inner; internal class InnerOf<U>; }
    private class NestedMethods
    {
        [Label(1)] public void Apply(Outer<int> input) { }
        [Label(1)] public void Apply(Outer<int>.Inner input) { }
        [Label(1)] public void Apply(Outer<int>.InnerOf<string> input) { }
        [Label(1)] public void Left() { } [Label(1)] public void Right() { }
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = true)]
    private sealed class TypeLabelAttribute(Type value) : Attribute { public Type Value => value; }
    private class TypeRoot { [TypeLabel(typeof(List<string>))] public virtual void Apply(int input) { } }
    private sealed class SameType : TypeRoot { [TypeLabel(typeof(List<string>))] public override void Apply(int input) { } }
    private sealed class OtherType : TypeRoot { [TypeLabel(typeof(List<int>))] public override void Apply(int input) { } }
    private class NestedTypeRoot { [TypeLabel(typeof(Outer<int>.InnerOf<string>))] public virtual void Apply(int input) { } }
    private sealed class SameNested : NestedTypeRoot { [TypeLabel(typeof(Outer<int>.InnerOf<string>))] public override void Apply(int input) { } }
    private sealed class OtherNested : NestedTypeRoot { [TypeLabel(typeof(Outer<string>.InnerOf<int>))] public override void Apply(int input) { } }
    private interface IRead { [ApplicationReadAction] void Apply(int input); }
    private sealed class Marked : IRead { public void Apply(int input) { } }
    private sealed class MultiMarked : IRead, ISecond { public void Apply(int input) { } }

    internal static IEnumerable<Endpoint> ReviewCases() =>
        new[] { typeof(MixedDirect), typeof(MixedLeaf), typeof(MixedRepeat), typeof(ReadRepeat), typeof(Different), typeof(Named),
            typeof(SameType), typeof(OtherType), typeof(SameNested), typeof(OtherNested), typeof(Marked), typeof(MultiMarked) }
            .Select(t => new Endpoint(t.Name, t, Method(t)));

    internal static readonly Type[] SampleScope = [..Declarations.Scope, typeof(LabelAttribute), typeof(LocalAttribute), typeof(TypeLabelAttribute)];

    internal static void Run(string output, string capture)
    {
        var tool = File.ReadAllText(Path.Combine(capture, "Inspect.cwd")).Trim();
        var index = new SourceIndex(tool, capture);
        Finding Inspect(Type service, Type? parameter = null)
        {
            var method = Method(service, parameter);
            return Declarations.Inspect(service, method, Members.Contracts(service, method), SampleScope, index.Locate);
        }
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
            Inventory.Family(Inventory.Independent(typeof(Split)).Single(), contracts) == "接口显式标准模板的真实实现" &&
            Inventory.Independent(typeof(Split)).Count() == 1);
        Check("未公开的动作从独立枚举排除", !Inventory.PublicAction(Method(typeof(Unpublished))) &&
            !Inventory.Independent(typeof(Unpublished)).Any());
        Check("禁止继承的特性不进入有效集", Inspect(typeof(Leaf)).Declarations.Single(d => d.Attribute == typeof(LocalAttribute).FullName).State == "not-inherited");
        Check("缺失来源不能进入候选", Declarations.Inspect(typeof(Middle), Method(typeof(Middle)), [], [typeof(LabelAttribute)], (_, _) => null).Category == Declarations.Unknown);
        var (fixtures, _) = Inventory.Discover(typeof(Samples).Assembly);
        var routeService = typeof(ContractFixtureService);
        var reflected = Inventory.Independent(routeService).ToArray();
        foreach (var (name, family) in new (string, string?)[] {
            ("Add", null), ("ReadPage", "接口显式标准模板的真实实现"), ("ReadList", "接口目标公开标准路由") })
        {
            var action = fixtures.Single(e => e.Service == routeService && e.Method.Name == name && !e.Key.EndsWith("/alias"));
            var mapped = Members.Contracts(routeService, action.Method);
            Check("接口映射与真实 MVC 模板 " + name,
                mapped.Length == 1 && Inventory.Family(action, mapped) == family &&
                reflected.Any(e => e.Key == action.Key && Members.Same(e.Method, action.Method)) == (family != null) &&
                (family != null || Inventory.Exclusion(mapped).Contains("无显式标准模板")));
        }
        var alias = fixtures.Single(e => e.Service == routeService && e.Key.EndsWith("/alias"));
        Check("标准映射目标的自定义别名按实际选择器排除", Inventory.Family(alias, Members.Contracts(routeService, alias.Method)) == null &&
            reflected.All(e => e.Key != alias.Key));
        var concrete = typeof(ConcreteFixtureService);
        var mvcPage = fixtures.Single(e => e.Service == concrete);
        Check("抽象公开槽派发至具体覆写，受保护对照无端点", mvcPage.Method.DeclaringType == concrete &&
            Inventory.Family(mvcPage, []) == "业务基类标准路由槽" && Inventory.Independent(concrete).Single().Key == mvcPage.Key);
        foreach (var type in new[] { typeof(MixedDirect), typeof(MixedLeaf), typeof(MixedRepeat) })
        {
            var f = Inspect(type);
            Check(type.Name + " 混合写与纯读冲突", f.Category == Declarations.Unknown && f.Pairs.Count == 0 &&
                f.Reason.Contains("混合资源写入口与应用纯读") && f.Declarations.All(d => d.Source != null));
        }
        Check("单一纯读声明重申", Inspect(typeof(ReadRepeat)).Category == Declarations.Candidate);
        var overloads = new[] { typeof(Outer<int>), typeof(Outer<int>.Inner), typeof(Outer<int>.InnerOf<string>) }
            .Select(t => Method(typeof(NestedMethods), t)).ToArray();
        var positions = overloads.Select(m => index.Locate(m, typeof(LabelAttribute))).ToArray();
        var lines = File.ReadAllLines(Path.Combine(tool, "tests", "Samples.cs"));
        var parameters = new[] { "Outer<int> input", "Outer<int>.Inner input", "Outer<int>.InnerOf<string> input" };
        Check("嵌套泛型重载由生产定位器定位各自的参数和特性行", positions.Distinct().Count() == 3 &&
            positions.Select((p, i) => p != null && lines[int.Parse(p.Split(':')[^2]) - 1].Contains(parameters[i])).All(b => b) &&
            overloads.Select(Members.Signature).Distinct().Count() == 3);
        var sameLine = new[] { "Left", "Right" }.Select(name => Declarations.Inspect(typeof(NestedMethods),
            typeof(NestedMethods).GetMethod(name)!, [], SampleScope, index.Locate).Declarations.Single()).ToArray();
        var a = sameLine[0];
        var b = sameLine[1];
        Check("同行两处、共享一处和两条缺失定位分列", a.Source != null && b.Source != null &&
            a.Source[..a.Source.LastIndexOf(':')] == b.Source[..b.Source.LastIndexOf(':')] &&
            Report.CountSites([a, a, b, a with { Source = null }, b with { Source = null }]) == (0, 2, 0, 2));
        var marked = Inspect(typeof(Marked));
        var multiple = Inspect(typeof(MultiMarked));
        Check("接口内部标点、单理由及多理由", marked.Category == Declarations.Unknown && marked.Reasons.Length == 1 &&
            marked.Reasons.Single().Contains('；') && multiple.Reasons.Length == 2);
        var shared = new[] { marked, multiple }.SelectMany(f => f.Declarations).ToArray();
        Check("两个动作共享接口位置、另有缺坐标接口关联", shared.Length == 2 && shared.All(d => d.Level == "interface") &&
            Report.CountSites([..shared, shared[0] with { Source = null }]) == (0, 0, 1, 1));
        foreach (var t in new[] { typeof(SameType), typeof(SameNested), typeof(OtherType), typeof(OtherNested) })
            Check(t.Name + " 闭合泛型或嵌套类型实参", Inspect(t).Category ==
                (t == typeof(SameType) || t == typeof(SameNested) ? Declarations.Candidate : Declarations.Retain));
        foreach (var t in new[] { typeof(InheritedPageFixtureService), typeof(HiddenPageFixtureService) })
        {
            var mvc = fixtures.Single(e => e.Service == t && e.Key.EndsWith(t == typeof(InheritedPageFixtureService) ? "/page" : "/hidden"));
            var family = Inventory.Family(mvc, [], out var introduced);
            var reflectedPage = Inventory.Independent(t).Any(e => e.Key == mvc.Key && Members.Same(e.Method, mvc.Method));
            Check(t.Name + " 中间覆写路线与隐藏对照", t == typeof(InheritedPageFixtureService)
                ? reflectedPage && family == "业务基类标准路由槽" && introduced?.DeclaringType == typeof(MiddlePageFixture)
                : !reflectedPage && family == null && introduced == null);
        }
        var reviews = ReviewCases().Select(e => new { e.Key, Service = Members.Name(e.Service), Method = Members.Signature(e.Method),
            Chain = Members.Chain(e.Method).Select(m => new { Member = Members.Signature(m), Source = index.Locate(m, null) }),
            ClassChain = Members.Hierarchy(e.Service).Select(Members.Name), Contracts = Members.Contracts(e.Service, e.Method).Select(Members.Signature), Finding = Inspect(e.Service) });
        File.WriteAllText(Path.Combine(output, "fixture-actions.json"), JsonSerializer.Serialize(reviews, Report.Json));
        File.WriteAllLines(Path.Combine(output, "samples.tsv"), passed);

        void Check(string title, bool condition)
        {
            if (!condition) throw new InvalidOperationException("样例失败：" + title);
            passed.Add(title + "\tPASS");
        }
    }

    private static MethodInfo Method(Type service, Type? parameter = null) =>
        service.GetMethod("Apply", [parameter ?? typeof(int)])!;

}
