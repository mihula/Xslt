namespace Xslt.XPath.Functions.Signatures;

/// <summary>
/// The XPath and XQuery Functions and Operators 3.1 function signatures, one line per function in the notation of
/// <see cref="SignatureParser"/> (<c>name: P1, P2, [Optional] -&gt; Result</c>; the default prefix is <c>fn</c>). The table lists every
/// signature of the specification, also of functions that other work packages implement: a signature without a function is never used.
/// </summary>
internal static class SignatureData
{
    public const string Fn = """
        node-name: [node()?] -> xs:QName?
        nilled: [node()?] -> xs:boolean?
        string: [item()?] -> xs:string
        data: [item()*] -> xs:anyAtomicType*
        base-uri: [node()?] -> xs:anyURI?
        document-uri: [node()?] -> xs:anyURI?
        error: [xs:QName?, xs:string, item()*] -> item()*
        trace: item()*, [xs:string] -> item()*
        abs: xs:numeric? -> xs:numeric?
        ceiling: xs:numeric? -> xs:numeric?
        floor: xs:numeric? -> xs:numeric?
        round: xs:numeric?, [xs:integer] -> xs:numeric?
        round-half-to-even: xs:numeric?, [xs:integer] -> xs:numeric?
        number: [xs:anyAtomicType?] -> xs:double
        format-integer: xs:integer?, xs:string, [xs:string?] -> xs:string
        format-number: xs:numeric?, xs:string, [xs:string?] -> xs:string
        random-number-generator: [xs:anyAtomicType?] -> map(xs:string, item())
        codepoints-to-string: xs:integer* -> xs:string
        string-to-codepoints: xs:string? -> xs:integer*
        compare: xs:string?, xs:string?, [xs:string] -> xs:integer?
        codepoint-equal: xs:string?, xs:string? -> xs:boolean?
        collation-key: xs:string, [xs:string] -> xs:base64Binary
        contains-token: xs:string*, xs:string, [xs:string] -> xs:boolean
        string-join: xs:anyAtomicType*, [xs:string] -> xs:string
        substring: xs:string?, xs:double, [xs:double] -> xs:string
        string-length: [xs:string?] -> xs:integer
        normalize-space: [xs:string?] -> xs:string
        normalize-unicode: xs:string?, [xs:string] -> xs:string
        upper-case: xs:string? -> xs:string
        lower-case: xs:string? -> xs:string
        translate: xs:string?, xs:string, xs:string -> xs:string
        encode-for-uri: xs:string? -> xs:string
        iri-to-uri: xs:string? -> xs:string
        escape-html-uri: xs:string? -> xs:string
        contains: xs:string?, xs:string?, [xs:string] -> xs:boolean
        starts-with: xs:string?, xs:string?, [xs:string] -> xs:boolean
        ends-with: xs:string?, xs:string?, [xs:string] -> xs:boolean
        substring-before: xs:string?, xs:string?, [xs:string] -> xs:string
        substring-after: xs:string?, xs:string?, [xs:string] -> xs:string
        matches: xs:string?, xs:string, [xs:string] -> xs:boolean
        replace: xs:string?, xs:string, xs:string, [xs:string] -> xs:string
        tokenize: xs:string?, [xs:string, xs:string] -> xs:string*
        analyze-string: xs:string?, xs:string, [xs:string] -> element(fn:analyze-string-result)
        resolve-uri: xs:string?, [xs:string] -> xs:anyURI?
        true: -> xs:boolean
        false: -> xs:boolean
        boolean: item()* -> xs:boolean
        not: item()* -> xs:boolean
        lang: xs:string?, [node()] -> xs:boolean
        dateTime: xs:date?, xs:time? -> xs:dateTime?
        years-from-duration: xs:duration? -> xs:integer?
        months-from-duration: xs:duration? -> xs:integer?
        days-from-duration: xs:duration? -> xs:integer?
        hours-from-duration: xs:duration? -> xs:integer?
        minutes-from-duration: xs:duration? -> xs:integer?
        seconds-from-duration: xs:duration? -> xs:decimal?
        year-from-dateTime: xs:dateTime? -> xs:integer?
        month-from-dateTime: xs:dateTime? -> xs:integer?
        day-from-dateTime: xs:dateTime? -> xs:integer?
        hours-from-dateTime: xs:dateTime? -> xs:integer?
        minutes-from-dateTime: xs:dateTime? -> xs:integer?
        seconds-from-dateTime: xs:dateTime? -> xs:decimal?
        timezone-from-dateTime: xs:dateTime? -> xs:dayTimeDuration?
        year-from-date: xs:date? -> xs:integer?
        month-from-date: xs:date? -> xs:integer?
        day-from-date: xs:date? -> xs:integer?
        timezone-from-date: xs:date? -> xs:dayTimeDuration?
        hours-from-time: xs:time? -> xs:integer?
        minutes-from-time: xs:time? -> xs:integer?
        seconds-from-time: xs:time? -> xs:decimal?
        timezone-from-time: xs:time? -> xs:dayTimeDuration?
        adjust-dateTime-to-timezone: xs:dateTime?, [xs:dayTimeDuration?] -> xs:dateTime?
        adjust-date-to-timezone: xs:date?, [xs:dayTimeDuration?] -> xs:date?
        adjust-time-to-timezone: xs:time?, [xs:dayTimeDuration?] -> xs:time?
        format-dateTime: xs:dateTime?, xs:string -> xs:string?
        format-dateTime: xs:dateTime?, xs:string, xs:string?, xs:string?, xs:string? -> xs:string?
        format-date: xs:date?, xs:string -> xs:string?
        format-date: xs:date?, xs:string, xs:string?, xs:string?, xs:string? -> xs:string?
        format-time: xs:time?, xs:string -> xs:string?
        format-time: xs:time?, xs:string, xs:string?, xs:string?, xs:string? -> xs:string?
        parse-ietf-date: xs:string? -> xs:dateTime?
        current-dateTime: -> xs:dateTime
        current-date: -> xs:date
        current-time: -> xs:time
        implicit-timezone: -> xs:dayTimeDuration
        default-collation: -> xs:string
        default-language: -> xs:language
        static-base-uri: -> xs:anyURI?
        resolve-QName: xs:string?, element() -> xs:QName?
        QName: xs:string?, xs:string -> xs:QName
        prefix-from-QName: xs:QName? -> xs:string?
        local-name-from-QName: xs:QName? -> xs:string?
        namespace-uri-from-QName: xs:QName? -> xs:anyURI?
        namespace-uri-for-prefix: xs:string?, element() -> xs:anyURI?
        in-scope-prefixes: element() -> xs:string*
        name: [node()?] -> xs:string
        local-name: [node()?] -> xs:string
        namespace-uri: [node()?] -> xs:anyURI
        root: [node()?] -> node()?
        path: [node()?] -> xs:string?
        has-children: [node()?] -> xs:boolean
        generate-id: [node()?] -> xs:string
        innermost: node()* -> node()*
        outermost: node()* -> node()*
        id: xs:string*, [node()] -> element()*
        element-with-id: xs:string*, [node()] -> element()*
        idref: xs:string*, [node()] -> node()*
        doc: xs:string? -> document-node()?
        doc-available: xs:string? -> xs:boolean
        collection: [xs:string?] -> item()*
        uri-collection: [xs:string?] -> xs:anyURI*
        unparsed-text: xs:string?, [xs:string] -> xs:string?
        unparsed-text-lines: xs:string?, [xs:string] -> xs:string*
        unparsed-text-available: xs:string?, [xs:string] -> xs:boolean
        environment-variable: xs:string -> xs:string?
        available-environment-variables: -> xs:string*
        parse-xml: xs:string? -> document-node(element(*))?
        parse-xml-fragment: xs:string? -> document-node()?
        serialize: item()*, [item()?] -> xs:string
        empty: item()* -> xs:boolean
        exists: item()* -> xs:boolean
        head: item()* -> item()?
        tail: item()* -> item()*
        insert-before: item()*, xs:integer, item()* -> item()*
        remove: item()*, xs:integer -> item()*
        reverse: item()* -> item()*
        subsequence: item()*, xs:double, [xs:double] -> item()*
        unordered: item()* -> item()*
        distinct-values: xs:anyAtomicType*, [xs:string] -> xs:anyAtomicType*
        index-of: xs:anyAtomicType*, xs:anyAtomicType, [xs:string] -> xs:integer*
        deep-equal: item()*, item()*, [xs:string] -> xs:boolean
        zero-or-one: item()* -> item()?
        one-or-more: item()* -> item()+
        exactly-one: item()* -> item()
        count: item()* -> xs:integer
        avg: xs:anyAtomicType* -> xs:anyAtomicType?
        max: xs:anyAtomicType*, [xs:string] -> xs:anyAtomicType?
        min: xs:anyAtomicType*, [xs:string] -> xs:anyAtomicType?
        sum: xs:anyAtomicType* -> xs:anyAtomicType
        sum: xs:anyAtomicType*, xs:anyAtomicType? -> xs:anyAtomicType?
        position: -> xs:integer
        last: -> xs:integer
        for-each: item()*, function(item()) as item()* -> item()*
        filter: item()*, function(item()) as xs:boolean -> item()*
        fold-left: item()*, item()*, function(item()*, item()) as item()* -> item()*
        fold-right: item()*, item()*, function(item(), item()*) as item()* -> item()*
        for-each-pair: item()*, item()*, function(item(), item()) as item()* -> item()*
        sort: item()*, [xs:string?, function(item()) as xs:anyAtomicType*] -> item()*
        apply: function(*), array(*) -> item()*
        function-lookup: xs:QName, xs:integer -> function(*)?
        function-name: function(*) -> xs:QName?
        function-arity: function(*) -> xs:integer
        load-xquery-module: xs:string, [map(*)] -> map(*)
        transform: map(*) -> map(*)
        parse-json: xs:string?, [map(*)] -> item()?
        json-doc: xs:string?, [map(*)] -> item()?
        json-to-xml: xs:string?, [map(*)] -> document-node()?
        xml-to-json: node()?, [map(*)] -> xs:string?
        """;

    public const string Math = """
        math:pi: -> xs:double
        math:exp: xs:double? -> xs:double?
        math:exp10: xs:double? -> xs:double?
        math:log: xs:double? -> xs:double?
        math:log10: xs:double? -> xs:double?
        math:pow: xs:double?, xs:numeric -> xs:double?
        math:sqrt: xs:double? -> xs:double?
        math:sin: xs:double? -> xs:double?
        math:cos: xs:double? -> xs:double?
        math:tan: xs:double? -> xs:double?
        math:asin: xs:double? -> xs:double?
        math:acos: xs:double? -> xs:double?
        math:atan: xs:double? -> xs:double?
        math:atan2: xs:double, xs:double -> xs:double
        """;

    public const string Map = """
        map:merge: map(*)*, [map(*)] -> map(*)
        map:size: map(*) -> xs:integer
        map:keys: map(*) -> xs:anyAtomicType*
        map:contains: map(*), xs:anyAtomicType -> xs:boolean
        map:get: map(*), xs:anyAtomicType -> item()*
        map:find: item()*, xs:anyAtomicType -> array(*)
        map:put: map(*), xs:anyAtomicType, item()* -> map(*)
        map:entry: xs:anyAtomicType, item()* -> map(*)
        map:remove: map(*), xs:anyAtomicType* -> map(*)
        map:for-each: map(*), function(xs:anyAtomicType, item()*) as item()* -> item()*
        """;

    public const string Array = """
        array:size: array(*) -> xs:integer
        array:get: array(*), xs:integer -> item()*
        array:put: array(*), xs:integer, item()* -> array(*)
        array:append: array(*), item()* -> array(*)
        array:subarray: array(*), xs:integer, [xs:integer] -> array(*)
        array:remove: array(*), xs:integer* -> array(*)
        array:insert-before: array(*), xs:integer, item()* -> array(*)
        array:head: array(*) -> item()*
        array:tail: array(*) -> array(*)
        array:reverse: array(*) -> array(*)
        array:join: array(*)* -> array(*)
        array:for-each: array(*), function(item()*) as item()* -> array(*)
        array:filter: array(*), function(item()*) as xs:boolean -> array(*)
        array:fold-left: array(*), item()*, function(item()*, item()*) as item()* -> item()*
        array:fold-right: array(*), item()*, function(item()*, item()*) as item()* -> item()*
        array:for-each-pair: array(*), array(*), function(item()*, item()*) as item()* -> array(*)
        array:sort: array(*), [xs:string?, function(item()*) as xs:anyAtomicType*] -> array(*)
        array:flatten: item()* -> item()*
        """;

    /// <summary>The atomic types that have a constructor function <c>xs:T($arg as xs:anyAtomicType?) as xs:T?</c>.</summary>
    public static readonly string[] ConstructorTypes =
    [
        "string", "boolean", "decimal", "float", "double", "duration", "dateTime", "time", "date", "gYearMonth", "gYear", "gMonthDay",
        "gDay", "gMonth", "hexBinary", "base64Binary", "anyURI", "QName", "normalizedString", "token", "language", "NMTOKEN", "Name",
        "NCName", "ID", "IDREF", "ENTITY", "integer", "nonPositiveInteger", "negativeInteger", "long", "int", "short", "byte",
        "nonNegativeInteger", "unsignedLong", "unsignedInt", "unsignedShort", "unsignedByte", "positiveInteger", "yearMonthDuration",
        "dayTimeDuration", "dateTimeStamp", "untypedAtomic",
    ];
}
