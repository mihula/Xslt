using System.Collections;
using System.Reflection;
using Xslt.Transform.Evaluate;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// The expression cache of <c>xsl:evaluate</c> (solution review, finding A8): it lives as long as the compiled stylesheet and its keys come from the input (expression text, base URI),
/// so it is bounded (<see cref="EvaluateInstruction.MaxCachedExpressions"/>, emptied when full) and nothing is compiled under its lock.
/// </summary>
public sealed class EvaluateCacheTests
{
    private const int Distinct = 2000;   // well above the bound

    private static string Sheet(string evaluate) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xsl:param name=\"n\" select=\"{Distinct}\"/><xsl:output method=\"text\"/>"
        + $"<xsl:template match=\"/\"><xsl:variable name=\"v\" as=\"xs:integer*\"><xsl:for-each select=\"1 to $n\">{evaluate}</xsl:for-each></xsl:variable><xsl:value-of select=\"sum($v)\"/></xsl:template></xsl:stylesheet>";

    private static string Run(XsltExecutable exe)
    {
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        return t.Transform().Serialize();
    }

    /// <summary>Every object of type <typeparamref name="T"/> reachable from <paramref name="root"/> through the fields of the engine's own objects and through collections.</summary>
    private static List<T> Reachable<T>(object root) where T : class
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var found = new List<T>();
        var todo = new Stack<object>();
        todo.Push(root);
        while (todo.Count > 0)
        {
            var o = todo.Pop();
            var type = o.GetType();
            if (o is string || type.IsPrimitive || type.IsEnum || o is Type || o is MemberInfo) continue;
            if (!type.IsValueType && !seen.Add(o)) continue;
            if (o is Delegate d)
            {
                foreach (var single in d.GetInvocationList()) if (single.Target is { } target) todo.Push(target);
                continue;
            }
            if (o is T hit) found.Add(hit);
            bool own = type.Assembly == typeof(XsltExecutable).Assembly && !type.IsArray;   // an array of the engine's objects is a collection
            if (!own && o is IEnumerable items)
            {
                foreach (var item in items) if (item != null) todo.Push(item);
                continue;
            }
            if (!own && !type.IsValueType) continue;   // foreign objects are not entered (pairs and tuples are)
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsPrimitive && !f.FieldType.IsPointer && f.GetValue(o) is { } value) todo.Push(value);
        }
        return found;
    }

    [Fact]
    public void DistinctExpressionTexts_DoNotGrowTheCacheBeyondItsBound()
    {
        var exe = T.Compile(Sheet("<xsl:evaluate xpath=\"concat(., ' + 1')\"/>"), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy });
        string expected = (Distinct * (long)(Distinct + 1) / 2 + Distinct).ToString();
        Assert.Equal(expected, Run(exe));
        var instruction = Assert.Single(Reachable<EvaluateInstruction>(exe.Model));
        Assert.InRange(instruction.CachedExpressions, 1, EvaluateInstruction.MaxCachedExpressions);
        Assert.Equal(expected, Run(exe));   // a second run over a cache that was emptied on the way
        Assert.InRange(instruction.CachedExpressions, 1, EvaluateInstruction.MaxCachedExpressions);
    }

    [Fact]
    public void DistinctBaseUris_DoNotGrowTheCacheBeyondItsBound()
    {
        // the base URI is part of the key and is as much input as the text
        var exe = T.Compile(Sheet("<xsl:evaluate xpath=\"'string-length(static-base-uri()) - 9'\" base-uri=\"http://x/{.}\"/>"), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy });
        long expected = 0;
        for (int i = 1; i <= Distinct; i++) expected += i.ToString().Length;
        Assert.Equal(expected.ToString(), Run(exe));
        Assert.InRange(Assert.Single(Reachable<EvaluateInstruction>(exe.Model)).CachedExpressions, 1, EvaluateInstruction.MaxCachedExpressions);
    }

    [Fact]
    public void FewExpressions_StayCached()
    {
        var exe = T.Compile(Sheet("<xsl:evaluate xpath=\"concat(. mod 3, ' + 1')\"/>"), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy });
        Run(exe);
        Assert.Equal(3, Assert.Single(Reachable<EvaluateInstruction>(exe.Model)).CachedExpressions);
    }

    [Fact]
    public void ConcurrentRunsOfOneExecutable_ShareTheCacheSafely()
    {
        // 8 runs at once, each with misses (distinct texts), hits (repeated texts) and several overflows of the bound: correct results, no deadlock, the bound holds
        var exe = T.Compile(Sheet("<xsl:evaluate xpath=\"concat(., ' + 1')\"/><xsl:evaluate xpath=\"concat(. mod 7, ' * 0')\"/>"), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy });
        string expected = (Distinct * (long)(Distinct + 1) / 2 + Distinct).ToString();
        var results = new string[8];
        var threads = Enumerable.Range(0, results.Length).Select(i => new Thread(() => results[i] = Run(exe))).ToList();
        threads.ForEach(t => t.Start());
        foreach (var t in threads) Assert.True(t.Join(TimeSpan.FromSeconds(120)), "a run did not finish");
        Assert.All(results, r => Assert.Equal(expected, r));
        Assert.All(Reachable<EvaluateInstruction>(exe.Model), i => Assert.InRange(i.CachedExpressions, 1, EvaluateInstruction.MaxCachedExpressions));
    }
}
