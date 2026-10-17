namespace Xslt.Transform.Static;

// Work package S5b: its XSLT 3.0 element and attribute rows (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element). See docs/xslt3-plan.md, decision 4.
internal static partial class XsltSchema
{
    private static void RegisterS5b(Builder b)
    {
        // xsl:merge: its children (merge-source+, merge-action, fallback*) and theirs are checked by StylesheetValidator.CheckS5b (ContentModel.Any).
        b.AddAttributes("number", "^start-at");   // xsl:number 3.0
        b.E("merge", "", ContentModel.Any, instruction: true, since30: true);
        b.E("merge-source", "name for-each-item for-each-source select! streamable:yn use-accumulators sort-before-merge:yn validation type", ContentModel.Any, since30: true);
        b.E("merge-key", "select lang:~ order:ascending|descending~ collation:~ case-order:upper-first|lower-first~ data-type:~", ContentModel.SequenceConstructor, since30: true);
        b.E("merge-action", "", ContentModel.SequenceConstructor, since30: true);
        // xsl:evaluate: dynamic XPath (the schema-aware part is accepted and ignored: this processor is not schema-aware).
        b.E("evaluate", "xpath! as context-item base-uri:~ with-params namespace-context schema-aware:yn~", ContentModel.WithParamsAndFallback, instruction: true, since30: true);
        // xsl:source-document: loads a document and processes it as a tree (streamable="yes" is accepted and runs non-streaming).
        b.E("source-document", "href! streamable:yn use-accumulators validation type", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("stream", "href! streamable:yn use-accumulators validation type", ContentModel.SequenceConstructor, instruction: true, since30: true);
    }
}
