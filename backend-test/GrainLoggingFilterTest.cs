using Microsoft.Extensions.Logging;
using Moq;
using PartyTown.Logging;

namespace BackendTest;

public class GrainLoggingFilterTest
{
    private sealed class Captured : ILogger<GrainLoggingFilter>
    {
        public List<(LogLevel Level, Exception? Error, string Text)> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, exception, formatter(state, exception)));
    }

    private static async Task<Captured> InvokeThrowingAsync(Exception thrown)
    {
        var logger = new Captured();
        var target = new Mock<IGrainContext>();
        target.Setup(t => t.GrainId).Returns(GrainId.Create("test", Guid.NewGuid().ToString()));
        var call = new Mock<IIncomingGrainCallContext>();
        call.Setup(c => c.TargetContext).Returns(target.Object);
        call.Setup(c => c.ImplementationMethod).Returns(typeof(GrainLoggingFilterTest).GetMethod(nameof(InvokeThrowingAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!);
        call.Setup(c => c.Invoke()).ThrowsAsync(thrown);

        var caught = await Assert.ThrowsAnyAsync<Exception>(() => new GrainLoggingFilter(logger).Invoke(call.Object));
        Assert.Same(thrown, caught);
        return logger;
    }

    [Fact]
    public async Task ACallCancelledByItsCaller_IsInformation_WithoutTheException()
    {
        foreach (var cancelled in new Exception[] { new OperationCanceledException(), new TaskCanceledException() })
        {
            var logger = await InvokeThrowingAsync(cancelled);

            var line = Assert.Single(logger.Lines, l => l.Level > LogLevel.Debug);
            Assert.Equal(LogLevel.Information, line.Level);
            Assert.Null(line.Error);
            Assert.Contains("cancelled", line.Text);
        }
    }

    [Fact]
    public async Task AnyOtherFailure_IsStillAnErrorWithTheException()
    {
        var failure = new InvalidOperationException("boom");
        var logger = await InvokeThrowingAsync(failure);

        var line = Assert.Single(logger.Lines, l => l.Level > LogLevel.Debug);
        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Same(failure, line.Error);
    }
}
