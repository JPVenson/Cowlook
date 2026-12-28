namespace Cowlook.Providers.Sieve.Script;

/// <summary>A test, or a combination of tests, that is written one test per line.</summary>
internal sealed record SieveTest(string Code, IReadOnlyList<SieveTest>? Parts = null)
{
    public static SieveTest AllOf(params IReadOnlyList<SieveTest> tests) => tests.Count == 1 ? tests[0] : new("allof", tests);

    public static SieveTest AnyOf(params IReadOnlyList<SieveTest> tests) => tests.Count == 1 ? tests[0] : new("anyof", tests);

    public static SieveTest Not(SieveTest test) => test with { Code = "not " + test.Code };

    /// <param name="column">Where the first line starts. The following tests are aligned with the first one.</param>
    public string Render(int column)
    {
        if (Parts is null)
        {
            return Code;
        }

        var start = column + Code.Length + 2;
        return $"{Code} ({string.Join(",\r\n" + new string(' ', start), Parts.Select(part => part.Render(start)))})";
    }
}
