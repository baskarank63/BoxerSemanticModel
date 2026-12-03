using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class DidYouMeanSuggesterTests
{
    // api-error-handling spec design decision 3: exact reproduction of the target doc's
    // worked example ("Unknown measure: 'sales.sell_excl_typo'. Did you mean 'sales.sell_excl_ty'?").
    [Fact]
    public void Suggest_ReproducesTheDocumentedWorkedExample()
    {
        var candidates = new[] { "sales.sell_excl_ty", "sales.sell_incl_ty", "sales.quantity" };

        var suggestion = DidYouMeanSuggester.Suggest("sales.sell_excl_typo", candidates);

        Assert.Equal("sales.sell_excl_ty", suggestion);
    }

    [Fact]
    public void Suggest_ReturnsNullWhenNothingIsCloseEnough()
    {
        var candidates = new[] { "branch.region", "branch.city", "branch.province" };

        var suggestion = DidYouMeanSuggester.Suggest("sales.completely_unrelated_xyz", candidates);

        Assert.Null(suggestion);
    }

    [Fact]
    public void Suggest_ReturnsNullForAnEmptyCandidateList()
    {
        var suggestion = DidYouMeanSuggester.Suggest("sales.revenu", []);

        Assert.Null(suggestion);
    }

    [Fact]
    public void Suggest_PicksTheClosestOfSeveralCandidates()
    {
        var candidates = new[] { "sales.revenue", "sales.region", "sales.reference" };

        var suggestion = DidYouMeanSuggester.Suggest("sales.revenu", candidates);

        Assert.Equal("sales.revenue", suggestion);
    }
}
