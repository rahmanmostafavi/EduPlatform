using EduPlatform.Api.Payments;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class PaymentCallbackPayloadValidatorTests
{
    [Fact]
    public void AcceptsBoundedProviderCallbackData()
    {
        var payload = new Dictionary<string, string>
        {
            ["status"] = "success",
            ["transaction_id"] = "provider-reference"
        };

        Assert.True(PaymentCallbackPayloadValidator.IsValid(payload));
    }

    [Fact]
    public void RejectsNullPayload()
    {
        Assert.False(PaymentCallbackPayloadValidator.IsValid(null));
    }

    [Fact]
    public void RejectsTooManyEntries()
    {
        var payload = Enumerable.Range(0, PaymentCallbackPayloadValidator.MaximumEntries + 1)
            .ToDictionary(index => $"key-{index}", _ => "value");

        Assert.False(PaymentCallbackPayloadValidator.IsValid(payload));
    }

    [Theory]
    [InlineData("", "value")]
    [InlineData("   ", "value")]
    [InlineData("valid-key", null)]
    public void RejectsInvalidKeysOrNullValues(string key, string? value)
    {
        var payload = new Dictionary<string, string> { [key] = value! };

        Assert.False(PaymentCallbackPayloadValidator.IsValid(payload));
    }

    [Fact]
    public void RejectsOversizedKeyAndValue()
    {
        var longKey = new string('k', PaymentCallbackPayloadValidator.MaximumKeyLength + 1);
        var longValue = new string('v', PaymentCallbackPayloadValidator.MaximumValueLength + 1);

        Assert.False(PaymentCallbackPayloadValidator.IsValid(new Dictionary<string, string> { [longKey] = "value" }));
        Assert.False(PaymentCallbackPayloadValidator.IsValid(new Dictionary<string, string> { ["key"] = longValue }));
    }

    [Fact]
    public void AcceptsPayloadAtEveryConfiguredLimit()
    {
        var payload = Enumerable.Range(0, PaymentCallbackPayloadValidator.MaximumEntries)
            .ToDictionary(
                index => index.ToString().PadLeft(PaymentCallbackPayloadValidator.MaximumKeyLength, 'k'),
                _ => new string('v', PaymentCallbackPayloadValidator.MaximumValueLength));

        Assert.True(PaymentCallbackPayloadValidator.IsValid(payload));
    }

    [Fact]
    public void AcceptsEmptyCallbackData()
    {
        Assert.True(PaymentCallbackPayloadValidator.IsValid(new Dictionary<string, string>()));
    }
}
