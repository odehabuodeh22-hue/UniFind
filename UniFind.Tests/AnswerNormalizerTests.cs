using Xunit;
using UniFind.Services;

namespace UniFind.Tests;

public class AnswerNormalizerTests
{
    [Theory]
    [InlineData("أحْمَد", "احمد")]
    [InlineData("  بطاقة   زرقاء ", "بطاقه زرقاء")]
    [InlineData(null, "")]
    public void NormalizeProducesComparableText(string? input, string expected)
    {
        Assert.Equal(expected, AnswerNormalizer.Normalize(input));
    }
}
