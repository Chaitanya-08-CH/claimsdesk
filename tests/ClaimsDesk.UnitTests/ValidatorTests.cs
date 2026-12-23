using System.Globalization;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Infrastructure;

namespace ClaimsDesk.UnitTests;

public sealed class ValidatorTests
{
    [Theory]
    [InlineData("1250.00", "1250.00")]
    [InlineData(" 1250.5 ", "1250.50")]
    [InlineData("0.01", "0.01")]
    [InlineData("9999999999.99", "9999999999.99")]
    public void Money_reads_exact_amounts(string input, string expected)
    {
        var validator = new Validator();

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), validator.Money("amount", input, false));
        Assert.Null(validator.Failure);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0.00")]
    [InlineData("-5.00")]
    [InlineData("1.234")]
    [InlineData("1,250.00")]
    [InlineData("1e3")]
    [InlineData("$5")]
    [InlineData("10000000000.00")]
    [InlineData("١٢")]
    public void Money_refuses_everything_else(string? input)
    {
        var validator = new Validator();

        validator.Money("amount", input, allowZero: false);

        Assert.NotNull(validator.Failure);
    }

    [Theory]
    [InlineData("InReview", true)]
    [InlineData("inreview", false)]
    [InlineData("1", false)]
    [InlineData("New,InReview", false)]
    public void Choices_match_a_name_exactly(string input, bool valid)
    {
        var validator = new Validator();

        validator.Choice<ClaimStatus>("status", input);

        Assert.Equal(valid, validator.Failure is null);
    }

    [Fact]
    public void Text_length_is_counted_like_the_database_counts_it()
    {
        var validator = new Validator();

        validator.Text("description", string.Concat(Enumerable.Repeat("🚗", 5)), 10, 2000);

        Assert.NotNull(validator.Failure);
    }

    [Fact]
    public void Search_text_cannot_smuggle_in_wildcards()
    {
        Assert.Equal(@"%50\%\_\\%", new SearchPatterns(@"50%_\").Anywhere);
    }
}
