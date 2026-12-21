public static class SBMarkdownTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var doc = SBMarkdown.Read( "# First ###\r\nsoft\rjoin  \nhard\\\nagain\n\nTwo\nlines\n---\n\n* * *\n###### Last #hash\n#not a heading" );
		var blocks = doc.Blocks;
		if ( blocks.Count != 6 || blocks[0].Kind != "h" || blocks[0].Level != 1 || blocks[0].Text != "First"
			|| blocks[1].Text != "soft\njoin  \nhard\\\nagain" || blocks[2].Level != 2 || blocks[2].Text != "Two\nlines"
			|| blocks[3].Kind != "hr" || blocks[4].Level != 6 || blocks[4].Text != "Last #hash" || blocks[5].Kind != "p" )
			failures.Add( "Heading boundaries, thematic break or inline break markers were lost." );

		blocks = SBMarkdown.Read( "3) Plan\n   - [X] ready\n     continued\n     + [ ] not yet\n1) Done\n\n- [x]word" ).Blocks;
		if ( blocks.Count != 5 || blocks[0].Info != "3." || blocks[1].Kind != "task" || blocks[1].Info != "checked" || blocks[1].Level != 2
			|| blocks[1].Text != "ready\ncontinued" || blocks[2].Level != 3 || blocks[2].Info != "unchecked" || blocks[3].Info != "4."
			|| blocks[4].Kind != "li" || blocks[4].Text != "[x]word" ) failures.Add( "Nested task indentation, task boundary or ordered list start was ignored." );

		blocks = SBMarkdown.Read( "> first\nlazy\n> next\n>\n> > inner\n\n> [!Warning]\n> fire  \n> exit\n\n> [!OTHER] plain" ).Blocks;
		if ( blocks.Count != 4 || blocks[0].Kind != "quote" || blocks[0].Level != 1 || blocks[0].Text != "first\nlazy\nnext"
			|| blocks[1].Level != 2 || blocks[1].Text != "inner" || blocks[2].Kind != "alert" || blocks[2].Info != "WARNING"
			|| blocks[2].Text != "fire  \nexit" || blocks[3].Kind != "quote" || blocks[3].Text != "[!OTHER] plain" )
			failures.Add( "Quote continuation, nesting or alert classification was lost." );

		doc = SBMarkdown.Read( "  ````cs extra\n  ```\n  [url]: https://wrong.org\n  ~~~~\n  `````  \n\n    x\n\n\t  y\n\n~~~\n# not a heading" );
		blocks = doc.Blocks;
		if ( doc.References.Count != 0 || blocks.Count != 3 || blocks[0].Kind != "code" || blocks[0].Info != "cs"
			|| blocks[0].Text != "```\n[url]: https://wrong.org\n~~~~" || blocks[1].Text != "x\n\n  y" || blocks[2].Text != "# not a heading" )
			failures.Add( "A short, mismatched or missing fence leaked markup, or literal code whitespace changed." );

		doc = SBMarkdown.Read( "[guide][How to] and [^A]\n\n[How  TO]:\n  <https://example.org/a(b)> \"Guide\"\n[how to]: #wrong\n[^A]: first\n    second\n\n# After" );
		blocks = doc.Blocks;
		if ( doc.References.Count != 2 || !doc.References.ContainsKey( "how to" ) || doc.References["how to"] != "https://example.org/a(b)"
			|| !doc.References.ContainsKey( "^a" ) || doc.References["^a"] != "#fn-a" || blocks.Count != 3 || blocks[1].Text != "After"
			|| blocks[2].Kind != "footnote" || blocks[2].Info != "a" || blocks[2].Text != "first\nsecond" )
			failures.Add( "Forward definitions, first-definition precedence or multiline footnote placement broke." );

		doc = SBMarkdown.Read( "[many\n words]: https://example.org/path(a)\n  'a long\ntitle'\n[bad]: https://example.org/unbalanced(\n\n[not a definition]" );
		if ( !doc.References.ContainsKey( "many words" ) || doc.References["many words"] != "https://example.org/path(a)"
			|| doc.References.ContainsKey( "bad" ) || doc.Blocks.Count != 2 || doc.Blocks[0].Text != "[bad]: https://example.org/unbalanced(" )
			failures.Add( "A multiline label or title leaked into text, or a malformed destination was consumed." );

		blocks = SBMarkdown.Read( "|a\\|b|``a`|b``|c|\n|:--|:-:|--:|\n`a\\|b`|two\n`oops|x|y|ignored\n\nA | B\n---|---|---" ).Blocks;
		if ( blocks.Count != 4 || blocks[0].Kind != "tr" || !blocks[0].Header || blocks[0].Cells.Count != 3 || blocks[0].Cells[0] != "a|b"
			|| blocks[0].Cells[1] != "``a`|b``" || blocks[0].Align[0] != "left" || blocks[0].Align[1] != "center" || blocks[0].Align[2] != "right"
			|| blocks[1].Header || blocks[1].Cells[0] != "`a|b`" || blocks[1].Cells[2] != "" || blocks[2].Cells.Count != 3
			|| blocks[2].Cells[0] != "`oops" || blocks[2].Cells[2] != "y" || blocks[3].Kind != "p" )
			failures.Add( "Table escapes, code pipes, alignment, ragged rows or mismatched divider handling broke." );

		blocks = SBMarkdown.Read( "<details open>\n<summary>**More**</summary>\n\n<details><summary>Inner</summary>body</details>\n```\n</details>\n```\n</details>\noutside" ).Blocks;
		if ( blocks.Count != 7 || blocks[0].Kind != "details" || blocks[0].Info != "open" || blocks[0].Text != "**More**"
			|| blocks[1].Text != "Inner" || blocks[2].Text != "body" || blocks[3].Kind != "end" || blocks[4].Kind != "code"
			|| blocks[4].Text != "</details>" || blocks[5].Kind != "end" || blocks[6].Text != "outside" )
			failures.Add( "Disclosure nesting or a literal closing tag in code changed the surrounding body." );

		doc = SBMarkdown.Read( "<!--\n[bad]: https://wrong.org\n-->\n<ul><li>One</li></ul>\n<p>**Mixed** <img src='https://example.org/x'></p>\n\n<div><script>bad</script></div>" );
		if ( doc.References.Count != 0 || doc.Blocks.Count != 3 || doc.Blocks[0].Kind != "html" || doc.Blocks[1].Kind != "p" || doc.Blocks[2].Kind == "html" )
			failures.Add( "Comments leaked definitions or mixed/unsupported HTML was promoted to reader markup." );

		doc = SBMarkdown.Read( ">>>>>>>>>>>>>>>>>>>>>>>>>>>>>> deep" );
		if ( !doc.Limited ) failures.Add( "Unbounded quote nesting was accepted." );
		var table = new StringBuilder( "<details>\n<summary>Rows</summary>\na|b|c|d|e|f|g|h\n-|-|-|-|-|-|-|-\n" );
		for ( var i = 0; i < 200; i++ ) table.Append( "x|\n" );
		doc = SBMarkdown.Read( table.ToString() );
		if ( !doc.Limited || doc.Blocks.Count == 0 || doc.Blocks[doc.Blocks.Count - 1].Kind != "end" )
			failures.Add( "Sparse rows were allowed to expand without bound or left an unbalanced disclosure." );
		doc = SBMarkdown.Read( "[ref]: https://example.org/" + new string( 'x', 4096 ) );
		if ( !doc.Limited || doc.References.Count != 0 || doc.Blocks.Count != 0 ) failures.Add( "An oversized destination was silently truncated." );
		return failures;
	}
}
