using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

/// <summary>Code-like text gets a language label; prose stays plain (docs/01 §5 P2).</summary>
public class CodeSnippetTests
{
    private const string CSharpSnippet = """
        using System;

        namespace Demo
        {
            public class Greeter
            {
                public void Hello()
                {
                    Console.WriteLine("hi");
                }
            }
        }
        """;

    private const string JsonSnippet = """
        {
            "name": "clothesline",
            "ports": [8080, 9090]
        }
        """;

    [Theory]
    [InlineData(CSharpSnippet, "C#")]
    [InlineData(JsonSnippet, "JSON")]
    [InlineData("SELECT * FROM clips WHERE pinned = 1;", "SQL")]
    [InlineData("<html><body><p>hi</p></body></html>", "HTML")]
    [InlineData("<note><to>you</to></note>", "XML")]
    [InlineData("#!/bin/bash\necho \"hi\"", "Shell")]
    public void Code_snippets_get_their_language(string snippet, string expected)
    {
        Assert.True(CodeSnippet.IsCode(snippet));
        Assert.Equal(expected, CodeSnippet.GuessLanguage(snippet));
    }

    [Fact]
    public void Python_function_is_recognised()
    {
        const string python = "def greet(name):\n    return f\"hi {name}\"";

        Assert.True(CodeSnippet.IsCode(python));
        Assert.Equal("Python", CodeSnippet.GuessLanguage(python));
    }

    [Fact]
    public void Arrow_functions_are_javascript()
    {
        const string js = "const add = (a, b) => {\n  return a + b;\n};";

        Assert.True(CodeSnippet.IsCode(js));
        Assert.Equal("JavaScript", CodeSnippet.GuessLanguage(js));
    }

    [Fact]
    public void Single_line_json_is_still_recognised()
    {
        const string json = "{ \"name\": \"clothesline\", \"ports\": [8080, 9090] }";

        Assert.True(CodeSnippet.IsCode(json));
        Assert.Equal("JSON", CodeSnippet.GuessLanguage(json));
    }

    [Theory]
    [InlineData("This is a normal paragraph about work. It has several sentences and no code markers at all, so it should stay a plain text card even when it is fairly long and wraps over two lines of prose.")]
    [InlineData("hello world")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("port = 8080")]
    [InlineData("see https://example.com for details")]
    [InlineData("TODO: fix the bug")]
    public void Prose_and_fragments_stay_plain(string? text)
    {
        Assert.False(CodeSnippet.IsCode(text));
        Assert.Null(CodeSnippet.GuessLanguage(text));
    }

    [Fact]
    public void Prose_containing_one_keyword_is_not_code()
    {
        const string prose = "We should return the document to the archive tomorrow morning, and also review the class schedule with the team before the sprint demo.";

        Assert.False(CodeSnippet.IsCode(prose));
        Assert.Null(CodeSnippet.GuessLanguage(prose));
    }
}
