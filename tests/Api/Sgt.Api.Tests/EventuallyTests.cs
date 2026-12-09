namespace Sgt.Api.Tests;

public sealed class EventuallyTests
{
    [Fact]
    public async Task Until_returns_when_condition_becomes_true_not_on_first_partial_result()
    {
        var calls = 0;

        var result = await Eventually.Until(() => Task.FromResult(++calls), n => n >= 3, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10));

        Assert.Equal(3, result);
    }

    [Fact]
    public async Task Until_returns_last_value_after_timeout_so_the_caller_assert_shows_what_was_missing()
    {
        var result = await Eventually.Until(() => Task.FromResult(1), n => n > 1, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(10));

        Assert.Equal(1, result);
    }
}
