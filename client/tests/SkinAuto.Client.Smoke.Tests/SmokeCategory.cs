namespace SkinAuto.Client.Smoke.Tests;

// Every stage carries a category, and every stage is [Explicit]. Together that is what keeps a suite which spends real
// money out of any run that did not ask for it: the solution builds these projects and an IDE lists the tests, but a plain
// `dotnet test` on the solution - or a click on "run all" - leaves them alone. Asking by category is how the pipeline and a
// developer opt in.
public static class SmokeCategory
{
    public const string Name = "Smoke";

    // The stages that touch live venues but never write: dry run, and the reads that decide whether writing is worth
    // trying. Split out so "exercise the whole pipeline against the real markets" can be run on its own, with no spend cap
    // and no confirmation, as often as you like. A stage here must never call SmokeSpend.Allow - if it needs the money
    // gate, it belongs under Name instead.
    public const string FreeName = "SmokeFree";

    // The read-only venue contract checks, also under FreeName: they call every read the client makes and fail when a reply
    // stops fitting our DTOs - drift the WireMock stubs cannot see, because they only ever replay the shape we expected.
    public const string ContractName = "Contract";
}