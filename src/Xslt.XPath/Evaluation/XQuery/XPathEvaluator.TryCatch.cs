using System.Text.RegularExpressions;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

public static partial class XPathEvaluator
{
    /// <summary><see cref="Exception.Data"/> key set on an error raised by the initializer of a global variable: it is not caught by <c>try</c>/<c>catch</c>.</summary>
    public const string GlobalInitializationErrorKey = "Xslt.XQuery.GlobalInitialization";

    private const string ErrNamespace = "http://www.w3.org/2005/xqt-errors";

    /// <summary>XQuery <c>try</c>/<c>catch</c>: dynamic errors of the try body are caught by the first clause whose name test matches the error code.</summary>
    private static ISequence EvalTryCatch(TryCatch e, DynamicContext c)
    {
        var savedScope = c.Scope;
        var savedItem = c.ContextItem;
        int savedPos = c.Position, savedSize = c.Size;
        XPathErrorException error;
        try
        {
            var r = Eval(e.Try, c);
            _ = r.Count; // force any deferred evaluation inside the try
            return r;
        }
        catch (XPathErrorException ex) when (IsCatchable(ex) && FindCatch(e, ex) >= 0)
        {
            error = ex;
        }
        c.Scope = savedScope;
        c.ContextItem = savedItem;
        c.Position = savedPos;
        c.Size = savedSize;
        var clause = e.Catches[FindCatch(e, error)];
        var code = ErrorCodeOf(error);
        var scope = new VarScope(new QName(ErrNamespace, "code", "err"), new XsQName(code), savedScope);
        scope = new VarScope(new QName(ErrNamespace, "description", "err"), new XsString(DescriptionOf(error)), scope);
        scope = new VarScope(new QName(ErrNamespace, "value", "err"), error.Value ?? Seq.Empty, scope);
        var loc = error.Location;
        scope = new VarScope(new QName(ErrNamespace, "module", "err"), loc?.Module is { } m ? new XsString(m) : Seq.Empty, scope);
        scope = new VarScope(new QName(ErrNamespace, "line-number", "err"), loc is { Line: > 0 } l ? XsInteger.Of(l.Line) : Seq.Empty, scope);
        scope = new VarScope(new QName(ErrNamespace, "column-number", "err"), loc is { Column: > 0 } cl ? XsInteger.Of(cl.Column) : Seq.Empty, scope);
        scope = new VarScope(new QName(ErrNamespace, "additional", "err"), Seq.Empty, scope);   // implementation-defined stack trace: none
        try
        {
            c.Scope = scope;
            return Eval(clause.Body, c);
        }
        finally { c.Scope = savedScope; }
    }

    /// <summary>Static errors found while evaluating (an unknown function or prefix discovered lazily) are not dynamic errors and are not caught; errors raised by <c>fn:error</c> always are.</summary>
    private static bool IsCatchable(XPathErrorException ex) =>
        !ex.Data.Contains(GlobalInitializationErrorKey) &&
        !(ex.ErrorName == null && Xslt.XPath.Security.SecurityErrorCodes.IsSecurityCode(ex.ErrorCode)) &&   // XSEC*: policy and limit violations abort the run
        (ex.ErrorName != null || !(ex is XPathStaticException || ex.ErrorCode.StartsWith("XPST", StringComparison.Ordinal) || ex.ErrorCode.StartsWith("XQST", StringComparison.Ordinal)));

    private static QName ErrorCodeOf(XPathErrorException ex) => ex.ErrorName ?? new QName(ErrNamespace, ex.ErrorCode, "err");

    private static string DescriptionOf(XPathErrorException ex)
    {
        var m = ex.Message;
        var prefix = Regex.Match(m, @"^" + Regex.Escape(ex.ErrorCode) + @"( at position \d+)?: ");
        return prefix.Success ? m[prefix.Length..] : m;
    }

    private static int FindCatch(TryCatch e, XPathErrorException ex)
    {
        var code = ErrorCodeOf(ex);
        for (int i = 0; i < e.Catches.Length; i++)
            foreach (var n in e.Catches[i].Names)
                if (NameTestMatches(n, code)) return i;
        return -1;
    }

    private static bool NameTestMatches(CatchNameTest n, QName code) => n.Kind switch
    {
        NodeTestKind.Wildcard => true,
        NodeTestKind.NsWildcard => code.Local == n.Local,
        NodeTestKind.PrefixWildcard => code.Namespace == n.Namespace,
        _ => code.Namespace == n.Name.Namespace && code.Local == n.Name.Local,
    };
}
