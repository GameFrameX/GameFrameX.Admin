using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DeclarationInspection;

try
{
    if (args.Length != 4) throw new ArgumentException("请通过 check.py 指定归档输入和输出目录");
    if (args[3] == "facts") SourceFacts.Export(args[0], args[1], args[2]);
    else if (args[3] == "samples") Samples.Run(args[1], args[2]);
    else Report.Run(args[0], args[1], args[2]);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("检查失败，不能形成完整结论：" + error);
    return 1;
}

namespace DeclarationInspection
{
    /// <summary>按完整动作键对账后生成可复查的逐动作报告。</summary>
    /// <remarks>Writes deterministic reports after checking endpoint identities and counts.</remarks>
    internal static class Report
    {
        internal static readonly JsonSerializerOptions Json = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>对账公开动作与独立枚举，将分类与来源写入空报告目录。</summary>
        /// <remarks>Reconciles both inventories and writes declaration evidence.</remarks>
        /// <param name="input">归档源码根目录 / Archived source root</param>
        /// <param name="output">临时报告目录 / Staging directory</param>
        /// <param name="capture">编译器输入记录目录 / Captured compiler arguments</param>
        internal static void Run(string input, string output, string capture)
        {
            var (endpoints, services) = Inventory.Discover();
            Unique(endpoints, "MVC");
            var expected = InventoryFor(services);
            Unique(expected, "独立反射");
            var included = new List<Endpoint>();
            var exclusions = new List<string>();
            var index = new SourceIndex(input, capture);
            var results = new List<ActionRecord>();
            foreach (var endpoint in endpoints.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                var (key, service, method) = endpoint;
                var contracts = Members.Contracts(service, method);
                var family = Inventory.Family(endpoint, contracts, out var routeSource);
                if (family == null)
                {
                    exclusions.Add(Line(key, Members.Name(service), Members.Signature(method),
                        "自定义动作", Inventory.Exclusion(contracts),
                        string.Join(" | ", contracts.Select(Members.Signature))));
                    continue;
                }
                included.Add(endpoint);
                var finding = Declarations.Inspect(service, method, contracts, Declarations.Scope, index.Locate);
                var chain = Members.Chain(method).Select(m => new Link(Members.Signature(m), index.Locate(m, null))).ToArray();
                if (chain.Any(link => link.Source == null))
                    finding = finding with { Category = Declarations.Unknown, Reasons = [..finding.Reasons, "执行或上游成员缺少唯一源码位置"], Pairs = [] };
                VerifyEffective(service, method, finding);
                results.Add(new(key, Members.Name(service), Members.Signature(method), family,
                    routeSource == null ? null : new Link(Members.Signature(routeSource), index.Locate(routeSource, null)), chain,
                    Members.Hierarchy(service).Select(Members.Name).ToArray(),
                    contracts.Select(Members.Signature).ToArray(), finding));
            }
            var reconcile = Reconcile(included, expected);
            var discovered = endpoints.Select(e => (e.Service, e.Method)).ToHashSet();
            foreach (var service in services)
            {
                // 为每个未公开成员保留签名；同一基类成员在各闭合服务下独立记录。
                foreach (var method in service.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                             .Where(m => m.DeclaringType != typeof(object) && !discovered.Contains((service, m))))
                {
                    var reason = !method.IsPublic ? "非公开成员" : method.IsStatic ? "静态成员" : method.IsSpecialName ? "特殊名称成员" :
                        method.IsDefined(typeof(Microsoft.AspNetCore.Mvc.NonActionAttribute), true) ? "NonAction（含继承）" :
                        method.IsGenericMethod ? "泛型方法" : "MVC 未生成动作描述符";
                    exclusions.Add(Line("", Members.Name(service), Members.Signature(method), "非动作", reason,
                        string.Join(" | ", Members.Contracts(service, method).Select(Members.Signature))));
                }
            }

            var detail = new List<string>();
            foreach (var row in results)
            {
                var f = row.Finding;
                foreach (var d in f.Declarations.Cast<Declaration?>().DefaultIfEmpty())
                    detail.Add(Line(row.Key, row.Service, row.Method, row.Chain[0].Source, row.Family, f.Category, f.Reason,
                        d?.Level, d?.Owner, d?.Role, d?.Attribute, d?.Arguments, d?.Inherited, d?.AllowMultiple, d?.State, d?.Source));
            }
            var locations = results.SelectMany(r => r.Finding.Declarations.Select(d => (r.Key, d))).ToArray();
            var counts = results.GroupBy(r => r.Finding.Category).ToDictionary(g => g.Key, g => g.Count());
            var summary = new StringBuilder("# Admin Web 标准继承动作声明查重\n\n供人工审阅。\n\n")
                .AppendLine($"MVC 共 {endpoints.Length} 个唯一端点；纳入 {results.Count} 个，排除自定义端点 {endpoints.Length - results.Count} 个。")
                .AppendLine($"独立反射枚举 {expected.Length} 个；双向键与成员差异 0，重复键 0。").AppendLine();
            if (counts.ContainsKey(Declarations.Unknown))
                summary.AppendLine("部分声明待核：请先查看 unknown.tsv 中的缺口。").AppendLine();
            foreach (var category in new[] { Declarations.Candidate, Declarations.Retain, Declarations.Unknown })
                summary.AppendLine($"- {category}：{counts.GetValueOrDefault(category)}");
            foreach (var group in results.GroupBy(r => r.Family).OrderBy(g => g.Key, StringComparer.Ordinal))
                summary.AppendLine($"- {group.Key}：{group.Count()}");
            summary.AppendLine().AppendLine("| 声明类型 | 已定位类声明 | 已定位方法声明 | 已定位接口声明 | 未定位关联¹ | 基类上执行的方法声明¹ | 具体服务上执行的方法声明¹ | 上游覆写声明¹ | 消费动作 |")
                .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var attr in Declarations.Scope)
            {
                var found = locations.Where(x => x.d.Attribute == attr.FullName).ToArray();
                var sites = CountSites(found.Select(x => x.d));
                var executions = results.SelectMany(r => r.Finding.Declarations.Where(d => d.Attribute == attr.FullName &&
                    d.Role == "executing-method").Select(d => d.Owner.StartsWith(r.Service + ".", StringComparison.Ordinal))).ToArray();
                summary.AppendLine($"| {attr.Name} | {sites.Classes} | {sites.Methods} | {sites.Interfaces} | {sites.Missing} | {executions.Count(v => !v)} | {executions.Count(v => v)} | {found.Count(x => x.d.Role == "override-ancestor")} | {found.Select(x => x.Key).Distinct().Count()} |");
            }
            summary.AppendLine().AppendLine("¹ 按动作与声明的关联计数。同一源码位置可以被多个端点消费。类级与方法级分别沿自己的继承链计算。");
            if (counts.ContainsKey(Declarations.Candidate))
            {
                summary.AppendLine().AppendLine("## 候选动作与声明两端").AppendLine();
                foreach (var row in results)
                foreach (var pair in row.Finding.Pairs)
                    summary.AppendLine($"- `{row.Key}` · {pair.Attribute} · `{pair.Restated}` ← `{pair.Upstream}`");
            }
            File.WriteAllText(Path.Combine(output, "summary.md"), summary.ToString());
            File.WriteAllText(Path.Combine(output, "actions.json"), JsonSerializer.Serialize(results, Json) + "\n");
            Write("details.tsv", "key\tservice\tmethod\texecutingSource\tfamily\tcategory\treason\tlevel\towner\trole\tattribute\targuments\tinherited\tallowMultiple\tstate\tsource", detail);
            Write("reconciliation.tsv", "key\tMVC service\tMVC member\treflection service\treflection member\tstatus", reconcile);
            Write("excluded.tsv", "key\tservice\tmember\tkind\treason\tinterfaceContracts", exclusions.Order(StringComparer.Ordinal));
            Write("duplicates.tsv", "key\torigin\tmember", []);
            Write("unknown.tsv", "key\treason", results.Where(r => r.Finding.Category == Declarations.Unknown).Select(r => Line(r.Key, r.Finding.Reason)));

            void Write(string file, string header, IEnumerable<string> lines) =>
                File.WriteAllLines(Path.Combine(output, file), lines.Prepend(header));
        }

        internal static (int Classes, int Methods, int Interfaces, int Missing) CountSites(IEnumerable<Declaration> declarations)
        {
            var rows = declarations.ToArray();
            int Known(string level) => rows.Where(d => d.Level == level && d.Source != null).Select(d => d.Source).Distinct().Count();
            return (Known("class"), Known("method"), Known("interface"), rows.Count(d => d.Source == null));
        }

        private static Endpoint[] InventoryFor(Type[] services) => services.SelectMany(Inventory.Independent).ToArray();

        private static void Unique(Endpoint[] rows, string origin)
        {
            var duplicates = rows.GroupBy(row => row.Key).Where(g => g.Count() > 1)
                .Select(g => g.Key + " → " + string.Join(" | ", g.Select(r => Members.Signature(r.Method)))).ToArray();
            if (duplicates.Length > 0) throw new InvalidDataException(origin + " 重复完整键：" + string.Join("\n", duplicates));
        }

        private static List<string> Reconcile(List<Endpoint> included, Endpoint[] independent)
        {
            var left = included.ToDictionary(row => row.Key);
            var right = independent.ToDictionary(row => row.Key);
            var rows = new List<string>();
            var differences = new List<string>();
            foreach (var key in left.Keys.Union(right.Keys).Order(StringComparer.Ordinal))
            {
                left.TryGetValue(key, out var mvc);
                right.TryGetValue(key, out var other);
                if (mvc == null || other == null || mvc.Service != other.Service || !Members.Same(mvc.Method, other.Method))
                    differences.Add($"{key}: MVC={mvc?.Method} independent={other?.Method}");
                else rows.Add(Line(key, Members.Name(mvc.Service), Members.Signature(mvc.Method), Members.Name(other.Service), Members.Signature(other.Method), "一致"));
            }
            if (differences.Count > 0 || rows.Count == 0)
                throw new InvalidDataException("独立枚举与报告无法对账：" + string.Join("\n", differences));
            return rows;
        }

        private static void VerifyEffective(Type service, MethodInfo method, Finding finding)
        {
            foreach (var (member, level) in new (MemberInfo, string)[] { (service, "class"), (method, "method") })
            foreach (var attr in Declarations.Scope)
            {
                var runtime = Attribute.GetCustomAttributes(member, attr, true).Length;
                var derived = finding.Declarations.Count(d => d.Level == level && d.Attribute == attr.FullName && d.State == "effective");
                if (runtime != derived) throw new InvalidDataException($"有效继承与 CLR 不符：{member} {attr}");
            }
        }

        private static string Line(params object?[] values) => string.Join("\t", values.Select(v => v?.ToString()?
            .Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n") ?? ""));

        private sealed record Link(string Member, string? Source);
        private sealed record ActionRecord(string Key, string Service, string Method, string Family, Link? RouteDeclaration, Link[] Chain,
            string[] ClassChain, string[] Contracts, Finding Finding);
    }
}
