namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// XSLT 3.0 section 19.4: how the nodes a construct returns relate to the streamed input document. The order is the order of the
/// spec's finite state automaton from "no streamed node" to "anywhere"; it is not a lattice order (see <see cref="PostureOps.Combine"/>).
/// </summary>
internal enum Posture
{
    /// <summary>No streamed node is returned (atomic values, function items, copies, constructed nodes, nodes of other documents).</summary>
    Grounded,
    /// <summary>Streamed nodes reached by the parent, ancestor[-or-self], attribute or namespace axes from the current position.</summary>
    Climbing,
    /// <summary>A sequence of streamed peer nodes in document order (none an ancestor of another): child and attribute steps, head(), outermost().</summary>
    Striding,
    /// <summary>Streamed nodes reached by descendant[-or-self] navigation: potentially nested, so no further downward navigation.</summary>
    Crawling,
    /// <summary>The nodes could be anywhere (following, preceding, ...): never streamable.</summary>
    Roaming,
}

/// <summary>Operations on postures defined by the specification.</summary>
internal static class PostureOps
{
    /// <summary>
    /// The combined posture of a choice operand group (19 intro, "combined posture"): roaming if any is roaming; grounded if all are grounded;
    /// climbing if climbing with the rest grounded; striding if striding with the rest grounded; crawling if crawling with the rest striding
    /// or grounded; otherwise (for example climbing with crawling) roaming. An empty group is grounded.
    /// </summary>
    public static Posture Combine(IEnumerable<Posture> postures)
    {
        bool climbing = false, striding = false, crawling = false;
        foreach (var p in postures)
        {
            switch (p)
            {
                case Posture.Roaming: return Posture.Roaming;
                case Posture.Climbing: climbing = true; break;
                case Posture.Striding: striding = true; break;
                case Posture.Crawling: crawling = true; break;
            }
        }
        if (climbing) return striding || crawling ? Posture.Roaming : Posture.Climbing;
        if (crawling) return Posture.Crawling;
        if (striding) return Posture.Striding;
        return Posture.Grounded;
    }
}
