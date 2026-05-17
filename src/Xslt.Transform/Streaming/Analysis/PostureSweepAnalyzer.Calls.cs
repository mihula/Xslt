using Xslt.XPath.Ast;

namespace Xslt.Transform.Streaming.Analysis;

// A3 replaces this file: the function table (19.8.9), static, dynamic and partial calls, named function references (19.8.8.11, 14, 15).
internal sealed partial class PostureSweepAnalyzer
{
    private partial PostureSweep WalkCalls(Expr e, in Focus focus, Env env) => PostureSweep.Unknown;
}
