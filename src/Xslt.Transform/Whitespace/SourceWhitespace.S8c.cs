namespace Xslt.Transform.Whitespace;

internal sealed partial class SourceWhitespaceRules
{
    /// <summary>
    /// XSLT 3.0 section 4.4: two xsl:strip-space / xsl:preserve-space name tests that can match the same element name, have the same import
    /// precedence and the same priority and disagree (one strips, the other preserves) are a static error (XTSE0270). XSLT 2.0 left the
    /// choice to the processor (the last declaration won), which <see cref="ShouldStrip"/> still does for the rules that do not conflict.
    /// </summary>
    private static void CheckConflicts(List<SpaceRule> rules)
    {
        for (int i = 0; i < rules.Count; i++)
            for (int j = i + 1; j < rules.Count; j++)
            {
                var a = rules[i]; var b = rules[j];
                if (a.Strip == b.Strip || a.Precedence != b.Precedence || a.Priority != b.Priority) continue;
                bool nsOverlap = a.Namespace == null || b.Namespace == null || a.Namespace == b.Namespace;
                bool localOverlap = a.Local == null || b.Local == null || a.Local == b.Local;
                if (nsOverlap && localOverlap)
                    throw new XsltStaticException("XTSE0270", "xsl:strip-space and xsl:preserve-space declarations conflict: an element name matches both with the same import precedence and priority");
            }
    }
}
