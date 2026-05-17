using Xslt.XPath.Ast;

namespace Xslt.Transform.Streaming.Analysis;

// A1 replaces this file: literals, variables, sequence, range, binary/unary, if/for/let/quantified/switch, constructors, lookups,
// instance of/treat/cast/castable, inline functions (docs/streaming-analysis.md, section 2.1).
internal sealed partial class PostureSweepAnalyzer
{
    private partial PostureSweep WalkExpressions(Expr e, in Focus focus, Env env) => PostureSweep.Unknown;
}
