using System.Diagnostics;

using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

using Microsoft.AspNetCore.Http;

using NSubstitute;

namespace AAS.TwinEngine.DataEngine.UnitTests.ApplicationLogic.Exceptions.Responses;

public class ErrorResultFactoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private readonly ErrorResultFactory _sut;

    public ErrorResultFactoryTests()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        _ = timeProvider.GetUtcNow().Returns(Now);
        _sut = new ErrorResultFactory(timeProvider);
    }

    [Theory]
    [InlineData(400, MessageType.Error)]
    [InlineData(404, MessageType.Error)]
    [InlineData(499, MessageType.Error)]
    [InlineData(500, MessageType.Exception)]
    [InlineData(503, MessageType.Exception)]
    public void Create_MapsStatusCodeToCodeAndMessageType(int statusCode, MessageType expectedMessageType)
    {
        var result = _sut.Create(new DefaultHttpContext(), statusCode, "text");

        var message = Assert.Single(result.Messages);
        Assert.Equal(statusCode.ToString(System.Globalization.CultureInfo.InvariantCulture), message.Code);
        Assert.Equal(expectedMessageType, message.MessageType);
        Assert.Equal("text", message.Text);
        Assert.Equal(Now, message.Timestamp);
    }

    [Fact]
    public void Create_WithoutActivity_UsesTraceIdentifierAsCorrelationId()
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = "0HN1GE7JPS9FA:00000001" };

        var result = _sut.Create(httpContext, 400, "text");

        Assert.Equal("0HN1GE7JPS9FA:00000001", Assert.Single(result.Messages).CorrelationId);
    }

    [Fact]
    public void Create_WithActivity_UsesTraceIdAsCorrelationId()
    {
        using var activity = new Activity("test");
        _ = activity.SetIdFormat(ActivityIdFormat.W3C).Start();

        var result = _sut.Create(new DefaultHttpContext { TraceIdentifier = "ignored" }, 400, "text");

        Assert.Equal(activity.TraceId.ToHexString(), Assert.Single(result.Messages).CorrelationId);
    }

    [Fact]
    public void Create_TruncatesCorrelationIdToIdtaMaximumLength()
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = new string('x', Message.CorrelationIdMaxLength + 10) };

        var result = _sut.Create(httpContext, 400, "text");

        Assert.Equal(Message.CorrelationIdMaxLength, Assert.Single(result.Messages).CorrelationId!.Length);
    }

    [Fact]
    public void Create_WithSeveralTexts_ReturnsOneMessagePerText()
    {
        var result = _sut.Create(new DefaultHttpContext(), 400, ["first", "second"]);

        Assert.Equal(["first", "second"], result.Messages.Select(m => m.Text));
        Assert.Single(result.Messages.Select(m => m.CorrelationId).Distinct());
    }
}
