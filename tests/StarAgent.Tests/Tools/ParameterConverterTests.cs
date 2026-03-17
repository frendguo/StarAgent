using System.Text.Json;
using StarAgent.Tools;

namespace StarAgent.Tests.Tools;

public class ParameterConverterTests
{
    [Fact]
    public void ToString_StringInput_ReturnsSameString()
    {
        var result = ParameterConverter.ToString("hello");

        Assert.Equal("hello", result);
    }

    [Fact]
    public void ToString_EmptyString_ReturnsEmptyString()
    {
        var result = ParameterConverter.ToString("");

        Assert.Equal("", result);
    }

    [Fact]
    public void ToString_JsonElementString_ReturnsStringValue()
    {
        var doc = JsonDocument.Parse("\"some text\"");
        var element = doc.RootElement;

        var result = ParameterConverter.ToString(element);

        Assert.Equal("some text", result);
    }

    [Fact]
    public void ToString_JsonElementNumber_ReturnsRawText()
    {
        var doc = JsonDocument.Parse("42");
        var element = doc.RootElement;

        var result = ParameterConverter.ToString(element);

        Assert.Equal("42", result);
    }

    [Fact]
    public void ToString_JsonElementBoolean_ReturnsRawText()
    {
        var doc = JsonDocument.Parse("true");
        var element = doc.RootElement;

        var result = ParameterConverter.ToString(element);

        Assert.Equal("true", result);
    }

    [Fact]
    public void ToString_JsonElementObject_ReturnsRawText()
    {
        var doc = JsonDocument.Parse("{\"key\":\"value\"}");
        var element = doc.RootElement;

        var result = ParameterConverter.ToString(element);

        Assert.Equal("{\"key\":\"value\"}", result);
    }

    [Fact]
    public void ToString_Null_ReturnsDefaultValue()
    {
        var result = ParameterConverter.ToString(null, "fallback");

        Assert.Equal("fallback", result);
    }

    [Fact]
    public void ToString_Null_WithNullDefault_ReturnsNull()
    {
        var result = ParameterConverter.ToString(null);

        Assert.Null(result);
    }

    [Fact]
    public void ToString_OtherObject_ReturnsToStringResult()
    {
        var result = ParameterConverter.ToString(123);

        Assert.Equal("123", result);
    }

    [Fact]
    public void ToString_ObjectWithCustomToString_UsesToString()
    {
        var obj = new CustomObj("custom_value");

        var result = ParameterConverter.ToString(obj);

        Assert.Equal("custom_value", result);
    }

    [Fact]
    public void ToInt_IntInput_ReturnsSameValue()
    {
        var result = ParameterConverter.ToInt(5, 0);

        Assert.Equal(5, result);
    }

    [Fact]
    public void ToInt_LongInput_CastsToInt()
    {
        var result = ParameterConverter.ToInt(100L, 0);

        Assert.Equal(100, result);
    }

    [Fact]
    public void ToInt_DoubleInput_CastsToInt()
    {
        var result = ParameterConverter.ToInt(3.7, 0);

        Assert.Equal(3, result);
    }

    [Fact]
    public void ToInt_StringInput_ParsesInt()
    {
        var result = ParameterConverter.ToInt("42", 0);

        Assert.Equal(42, result);
    }

    [Fact]
    public void ToInt_InvalidString_ReturnsDefault()
    {
        var result = ParameterConverter.ToInt("abc", 99);

        Assert.Equal(99, result);
    }

    [Fact]
    public void ToInt_JsonElementNumber_ReturnsIntValue()
    {
        var doc = JsonDocument.Parse("7");
        var result = ParameterConverter.ToInt(doc.RootElement, 0);

        Assert.Equal(7, result);
    }

    [Fact]
    public void ToInt_Null_ReturnsDefault()
    {
        var result = ParameterConverter.ToInt(null, 55);

        Assert.Equal(55, result);
    }

    [Fact]
    public void ToBool_TrueBoolean_ReturnsTrue()
    {
        Assert.True(ParameterConverter.ToBool(true));
    }

    [Fact]
    public void ToBool_FalseBoolean_ReturnsFalse()
    {
        Assert.False(ParameterConverter.ToBool(false));
    }

    [Fact]
    public void ToBool_TrueString_ReturnsTrue()
    {
        Assert.True(ParameterConverter.ToBool("true"));
    }

    [Fact]
    public void ToBool_FalseString_ReturnsFalse()
    {
        Assert.False(ParameterConverter.ToBool("false"));
    }

    [Fact]
    public void ToBool_InvalidString_ReturnsFalse()
    {
        Assert.False(ParameterConverter.ToBool("abc"));
    }

    [Fact]
    public void ToBool_JsonElementTrue_ReturnsTrue()
    {
        var doc = JsonDocument.Parse("true");
        Assert.True(ParameterConverter.ToBool(doc.RootElement));
    }

    [Fact]
    public void ToBool_JsonElementFalse_ReturnsFalse()
    {
        var doc = JsonDocument.Parse("false");
        Assert.False(ParameterConverter.ToBool(doc.RootElement));
    }

    [Fact]
    public void ToBool_Null_ReturnsFalse()
    {
        Assert.False(ParameterConverter.ToBool(null));
    }

    private record CustomObj(string Value)
    {
        public override string ToString() => Value;
    }
}
