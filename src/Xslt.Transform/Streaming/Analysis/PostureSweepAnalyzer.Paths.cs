using Xslt.XPath.Ast;

namespace Xslt.Transform.Streaming.Analysis;

// A2 replaces this file: Path, Filter, SimpleMap, axis steps and predicates (19.8.8.7 to 19.8.8.10, scanning expressions, axis table).
internal sealed partial class PostureSweepAnalyzer
{
    private partial PostureSweep WalkPaths(Expr e, in Focus focus, Env env) => PostureSweep.Unknown;
}
