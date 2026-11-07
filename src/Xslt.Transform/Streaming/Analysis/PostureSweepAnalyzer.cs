using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// The expression walker (XSLT 3.0 19.8.8, 19.8.9): computes the intrinsic posture and sweep of an XPath expression in a focus. The usage of an
/// operand belongs to the parent's operand role and is applied by the parent through <see cref="GeneralRules"/>, so <see cref="Walk"/> takes none.
/// The dispatch is fixed here; the rules are filled in by separate packages, each in its own file of this partial class:
/// A1 <c>PostureSweepAnalyzer.Expressions.cs</c> (everything except paths and calls), A2 <c>PostureSweepAnalyzer.Paths.cs</c>
/// (Path, Filter, SimpleMap, axis steps), A3 <c>PostureSweepAnalyzer.Calls.cs</c> (function calls, dynamic and partial calls, named references).
/// A construct without an implemented rule is <see cref="PostureSweep.Unknown"/>: accepted.
/// </summary>
internal sealed partial class PostureSweepAnalyzer
{
    public PostureSweep Walk(Expr e, in Focus focus, Env env)
    {
        CompileGuard.Check();   // RT-13: a deep tree is XSEC0002, not a stack overflow
        return e switch
        {
            Path or Filter or SimpleMap => WalkPaths(e, focus, env),
            FunctionCall or DynamicCall or PartialCall or NamedFunctionRef => WalkCalls(e, focus, env),
            _ => WalkExpressions(e, focus, env),
        };
    }

    private partial PostureSweep WalkExpressions(Expr e, in Focus focus, Env env);
    private partial PostureSweep WalkPaths(Expr e, in Focus focus, Env env);
    private partial PostureSweep WalkCalls(Expr e, in Focus focus, Env env);
}
