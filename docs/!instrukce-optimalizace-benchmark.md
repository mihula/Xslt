Cíl je vytvořit plnohodnotnou, nativní a spolehlivou XSLT 2.0 / XPath 2.0 (3.x) knihovnu v C# (založenou na moderním .NET 10), která by nabídla to, co v ekosystému tak zoufale chybí (alternativu k těžkému Saxonu a opuštěnému XSLT 1.0 stacku).

Budu chtít přejít k fázi **stresového testování, měření a tvrdých optimalizací**, budu potřebovat specifický arzenál, který prověří limity AST, parseru a paměťového modelu.

Zde je strategický plán a sada nástrojů, jak postavit robustní stress testy a benchmarky specificky pro XSLT/XPath engine v C# .NET 10:

---

### 1. Návrh specializovaných Stress Testů (Co otestovat před publikací)

Běžné unit testy odhalí logické chyby, ale stresové testy musí prověřit chování enginu v extrémních podmínkách, kde se láme chleba mezi pomalým a bleskovým enginem:

* **Stres test hlubokého zanoření (Deep Tree Recursion Test):**
* *Vstup:* XML dokument s hloubkou elementů $N > 1000$ (např. stromová struktura s rekurzivními `xsl:apply-templates`).
* *Cíl:* Ověřit, že váš parser a evaluator nezpůsobí `StackOverflowException` na spravovaném zásobníku (call stacku) a že vyhodnocování os (`descendant`, `ancestor`) zvládá iterativní nebo efektivně optimalizovaný průchod bez zbytečného alokování kontextů.


* **Stres test masivního seskupování (`xsl:for-each-group`):**
* *Vstup:* Obří plochý XML soubor obsahující 500 000+ položek, kde požadujete seskupení podle dynamického klíče.
* *Cíl:* Otestovat, zda váš engine efektivně indexuje klíče v paměti (např. pomocí rychlých hašovacích struktur s využitím `ReadOnlySpan` nebo `Memory<T>`) nebo zda nespadne do $O(N^2)$ složitosti.


* **Stres test alokací paměti (GC Pressure / Allocation Stress):**
* *Vstup:* Dávkové zpracování 10 000 středně velkých XML souborů v rychlém sledu.
* *Cíl:* Sledovat chování Garbage Collectoru (Gen 0/1/2 collections). Cílem je dosáhnout **nulových nebo minimálních alokací na haldě** (zero-allocation parsing) při parsování atributů a názvů uzlů.



---

### 2. Návrh Benchmarksu v .NET 10 (BenchmarkDotNet)

Pro měření a porovnávání optimalizací si postavte dedikovaný benchmarkový projekt pomocí knihovny **BenchmarkDotNet**. Měl by měřit následující scénáře:

```csharp
[MemoryDiagnoser] // Klíčové: ukáže vám přesný počet alokovaných bajtů a GC kolekce
public class XsltEngineBenchmarks
{
    private string _xmlInput;
    private string _stylesheet;
    private Xsl2Engine _engine;

    [GlobalSetup]
    public void Setup()
    {
        _xmlInput = File.ReadAllText("data/large-invoice.xml");
        _stylesheet = File.ReadAllText("transforms/transform.xslt");
        _engine = new Xsl2Engine();
    }

    [Benchmark(Baseline = true)]
    public void RunBaselineTransform()
    {
        // Vaše aktuální implementace transformace
        _engine.Transform(_xmlInput, _stylesheet);
    }

    [Benchmark]
    public void RunOptimizedTransform()
    {
        // Vaše nová optimalizovaná verze (např. se streamingem nebo span-based parsováním)
        _engine.TransformOptimized(_xmlInput, _stylesheet);
    }
}

```

---

### 3. Moderní optimalizační techniky pro .NET 10, které můžete nasadit

Až budete ladit výkon, .NET 10 vám dává do rukou nástroje, kterými můžete překonat i tradiční C++ knihovny:

1. **Span-based Tokenization & Parsing:**
* Při parsování XPath výrazů nebo čtení názvů elementů z `XmlReaderu` se vyhněte vytváření podřetězců (`string.Substring`). Místo toho pracujte s `ReadOnlySpan<char>` a `ReadOnlyMemory<char>`, což drží nulové alokace.


2. **Pooling objektů (`ArrayPool<T>` / `ObjectPool`):**
* Během vyhodnocování sekvencí (`XdmSequence`) a mezilehlých výsledků AST vzniká obrovské množství dočasných polí pro seznamy položek. Využitím `ArrayPool<T>.Shared` pro vnitřní buffery radikálně snížíte tlak na Garbage Collector.


3. **Interning názvů (Name Pooling / QName Table):**
* XSLT a XPath neustále porovnávají jména elementů, atributů a namespace URI. Pokud si jména převedete na interní celočíselné ID (indexy v globální tabulce řetězců), veškerá porovnání v AST se zúží na rychlé porovnávání integerů (`int`), což dramaticky zrychlí vyhodnocování podmínek a os.


4. **Lazy Evaluation a Struct Enumerátory:**
* Nikdy neplňte sekvence do plných `List<T>` kolekcí, pokud to není nutné. Definujte sekvence jako vlastní `struct` enumerátory implementující vzor `IEnumerator` nebo využívající moderní `IAsyncEnumerable` / nízkoúrovňové iterátory, aby se vyhodnocovaly lenivě (lazy) pouze tehdy, když si o to volající prvek řekne.



Až se dokončí kompletní scope a bude možné se vrhnout na profilování paměti a rychlosti, můžeme se pustit do detailního návrhu těchto optimalizačních struktur a napsat přesný kód pro benchmarky!