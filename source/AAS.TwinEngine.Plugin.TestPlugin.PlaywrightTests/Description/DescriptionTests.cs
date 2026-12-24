using System.Text.Json;

namespace AAS.TwinEngine.Plugin.TestPlugin.PlaywrightTests.Description;

/// <summary>
/// Tests for Description endpoints
/// </summary>
public class DescriptionTests : ApiTestBase
{
    private const string Area = "Description";
    private const string DescriptionUrl = "/description";
    private const string ExpectedFile = "GetDescription_Expected.json";
    private const int RepeatedCallCount = 5;
    [Fact]
    public async Task GetDescription_ShouldReturnSuccess_ContentAsExpected()
    {
        // Arrange
        const string url = "/description";

        // Act
        var response = await ApiContext.GetAsync(url);

        // Assert
        AssertSuccessResponse(response);

        var content = await response.TextAsync();
        Assert.False(string.IsNullOrEmpty(content));

        var json = JsonDocument.Parse(content);
        Assert.NotNull(json);

        await CompareJsonAsync(json, Path.Combine(Directory.GetCurrentDirectory(), "Description", "TestData", "GetDescription_Expected.json"));
    }

    [Fact]
    public async Task GetDescription_ShouldReturnJsonContentType()
    {
        // Act
        var response = await ApiContext.GetAsync(DescriptionUrl);

        // Assert
        Assert.True(response.Status == 200, $"Expected 200 for {DescriptionUrl} but got {response.Status}: {await response.TextAsync()}");
        var contentType = response.Headers.GetValueOrDefault("content-type") ?? string.Empty;
        Assert.True(contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase), $"Expected application/json Content-Type for {DescriptionUrl} but got '{contentType}'");
    }

    [Fact]
    public async Task GetDescription_CalledRepeatedly_ShouldReturnIdenticalBodies()
    {
        // Arrange
        var bodies = new List<string>();

        // Act
        for (var call = 1; call <= RepeatedCallCount; call++)
        {
            var response = await ApiContext.GetAsync(DescriptionUrl);
            Assert.True(response.Status == 200, $"Call {call}: expected 200 for {DescriptionUrl} but got {response.Status}: {await response.TextAsync()}");
            bodies.Add(await response.TextAsync());
        }

        // Assert
        Assert.All(bodies, body => Assert.Equal(bodies[0], body));
    }

    [Fact]
    public async Task GetDescription_CalledConcurrently_ShouldReturnIdenticalBodies()
    {
        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, RepeatedCallCount).Select(_ => ApiContext.GetAsync(DescriptionUrl)));

        // Assert
        Assert.All(responses, response => Assert.True(response.Status == 200, $"Expected 200 for concurrent {DescriptionUrl} call but got {response.Status}"));
        var bodies = await Task.WhenAll(responses.Select(response => response.TextAsync()));
        Assert.All(bodies, body => Assert.Equal(bodies[0], body));
    }

    [Theory]
    [InlineData("/description?unknown=value")]
    [InlineData("/description/")]
    public async Task GetDescription_WithIgnorableUrlVariation_ShouldReturnSuccess_ContentAsExpected(string url)
    {
        await AssertContentAsExpectedAsync(url, Area, ExpectedFile);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task Description_WithUnsupportedMethod_ShouldReturnMethodNotAllowed(string method)
    {
        // Act
        var response = await ApiContext.FetchAsync(DescriptionUrl, new() { Method = method });

        // Assert
        Assert.True(response.Status == 405, $"Expected 405 for {method} {DescriptionUrl} but got {response.Status}: {await response.TextAsync()}");
        var allow = response.Headers.GetValueOrDefault("allow") ?? string.Empty;
        Assert.True(allow.Contains("GET", StringComparison.OrdinalIgnoreCase), $"Expected Allow header to contain GET for {method} {DescriptionUrl} but got '{allow}'");
    }
}
