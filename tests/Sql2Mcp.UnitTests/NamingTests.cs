using Sql2Mcp.Core;

namespace Sql2Mcp.UnitTests;

public class NamingTests
{
    [Theory]
    [InlineData("Customers", "customers")]
    [InlineData("ByCity", "by_city")]
    [InlineData("OrderDetails", "order_details")]
    [InlineData("Order Details", "order_details")]
    [InlineData("HTMLPages", "html_pages")]
    [InlineData("IBAN", "iban")]
    [InlineData("tblCustomers", "tbl_customers")]
    [InlineData("Address2Line", "address2_line")]
    [InlineData("customer_id", "customer_id")]
    [InlineData("Weird]Name!", "weird_name")]
    [InlineData("Straße", "strasse")]
    [InlineData("Größe", "groesse")]
    public void ToSnakeCase_SplitsWordsAndKeepsOnlySimpleCharacters(string name, string expected)
    {
        Assert.Equal(expected, NameConverter.ToSnakeCase(name));
    }

    [Theory]
    [InlineData("ByCityAsync", "by_city")]
    [InlineData("ByCity", "by_city")]
    [InlineData("Async", "async")]
    public void ToQueryName_DropsTheAsyncSuffix(string method, string expected)
    {
        Assert.Equal(expected, NameConverter.ToQueryName(method));
    }

    [Theory]
    [InlineData("Password")]
    [InlineData("PasswordHash")]
    [InlineData("api_key")]
    [InlineData("ApiKey")]
    [InlineData("RefreshToken")]
    [InlineData("IBAN")]
    [InlineData("CustomerIban")]
    [InlineData("Pin")]
    [InlineData("Kennwort")]
    public void LooksSensitive_FlagsTypicalSecretNames(string name)
    {
        Assert.True(SensitiveNames.LooksSensitive(name));
    }

    [Theory]
    [InlineData("Shipping")]
    [InlineData("Hashtag")]
    [InlineData("City")]
    [InlineData("Pinned")]
    [InlineData("Description")]
    public void LooksSensitive_IgnoresNamesThatOnlyContainAShortTerm(string name)
    {
        Assert.False(SensitiveNames.LooksSensitive(name));
    }

    [Fact]
    public void Suggest_FindsTheClosestName()
    {
        Assert.Equal("City", NameSuggester.Suggest("Citty", ["Id", "Name", "City", "Country"]));
    }

    [Fact]
    public void Suggest_ReturnsNothingWhenNoNameIsClose()
    {
        Assert.Null(NameSuggester.Suggest("Turnover", ["Id", "Name", "City"]));
    }
}
