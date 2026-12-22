using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Reflection;
using Breen;

record CompileProblem( string File, int Line, int Column, string Code, string Message );

// Publishes the scripts into one Breen module with the editor's networking wrappers:
// one batch of every file, and on failure the failing file left out and the rest tried again (so one bad
// file doesn't hide the others). Then the checks for what publishes but fails when it runs: names Breen leaves to be
// looked up at run time that nothing defines, and method bodies that don't compile (Breen compiles a body the first
// time it runs).
static class SuperuserCompiler
{
	const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
	static readonly System.Text.RegularExpressions.Regex DependencyType = new( @"(?:requires unavailable type|depends on pending declaration) '([^']+)'" );

	public static List<CompileProblem> Compile( SuperuserEngine engine, Dictionary<string, string> sources, out IReadOnlyList<Type> published )
	{
		published = Array.Empty<Type>();
		var declarations = Declarations( sources, out var topLevel );
		var problems = new List<CompileProblem>();
		var remaining = new Dictionary<string, string>( sources, StringComparer.Ordinal );
		var droppedTypes = new HashSet<string>( StringComparer.Ordinal );
		for ( int round = 0; round <= sources.Count && remaining.Count > 0; round++ )
		{
			var found = new List<CompileProblem>();
			if ( Publish( engine, remaining, declarations, found ) is { } code )
			{
				problems.AddRange( found );
				published = code.Module.Types;
				// Names of the types in dropped files are missing because of those files' own errors
				var known = new HashSet<string>( topLevel, StringComparer.Ordinal );
				known.UnionWith( droppedTypes );
				problems.AddRange( UnresolvedNames( code.Module, code.Code, known ) );
				problems.AddRange( BrokenBodies( code.Module, known ) );
				problems.RemoveAll( p => p.Code == "SCR_TYPE" && remaining.TryGetValue( p.File, out var text ) && ProtectedByTypeCheck( p, text ) );
				return problems;
			}

			// Like the editor, leave the failing files out and publish the rest. A file whose only errors are needing
			// another script type that isn't ready waits for the next round (its cause is elsewhere), unless it needs a
			// type already left out (then it goes too, unreported: the cause was reported). With causes only in such
			// cycles, the first failing file goes, as the editor drops one file a round.
			problems.AddRange( found.Where( p => !remaining.ContainsKey( p.File ?? "" ) ) );
			if ( found.Count == 0 ) problems.Add( new CompileProblem( "", 0, 0, "SCR_UNCHECKED", "Breen refused publication without a diagnostic." ) );
			var failing = found.Where( p => remaining.ContainsKey( p.File ?? "" ) ).ToList();
			if ( failing.Count == 0 ) return problems;
			string Needs( CompileProblem p ) => p.Code == "SCR_DEPENDENCY" && DependencyType.Match( p.Message ) is { Success: true } m
				? declarations.Keys.FirstOrDefault( t => System.Text.RegularExpressions.Regex.IsMatch( m.Groups[1].Value, $@"\b{t}\b" ) ) : null;
			var byFile = failing.GroupBy( p => p.File ).ToList();
			var causes = byFile.Where( g => g.Any( p => Needs( p ) is null ) ).Select( g => g.Key ).ToList();
			var consequences = byFile.Where( g => g.All( p => Needs( p ) is { } t && droppedTypes.Contains( t ) ) ).Select( g => g.Key ).ToList();
			if ( causes.Count == 0 && consequences.Count == 0 ) causes.Add( failing[0].File );
			problems.AddRange( failing.Where( p => causes.Contains( p.File ) ) );
			foreach ( var file in causes.Concat( consequences ) )
			{
				remaining.Remove( file );
				droppedTypes.UnionWith( declarations.Where( d => d.Value == file ).Select( d => d.Key ) );
			}
		}
		return problems;
	}

	// A type operation executes lazily. A preceding guard which returns if an
	// optional addon is missing makes the operation unreachable in that case.
	static bool ProtectedByTypeCheck( CompileProblem problem, string source )
	{
		var tree = CSharpSyntaxTree.ParseText( source, new CSharpParseOptions( kind: Microsoft.CodeAnalysis.SourceCodeKind.Script ) );
		if ( problem.Line < 1 || problem.Line > tree.GetText().Lines.Count ) return false;
		var line = tree.GetText().Lines[problem.Line - 1];
		var token = tree.GetRoot().FindToken( Math.Min( line.End, line.Start + Math.Max( 0, problem.Column - 1 ) ) );
		return Guarded( token.Parent, name => problem.Message.StartsWith( $"Type '{name}' is unavailable", StringComparison.Ordinal ) );
	}

	internal static bool Guarded( Microsoft.CodeAnalysis.SyntaxNode node, Func<string, bool> matches )
	{
		foreach ( var block in node.AncestorsAndSelf().OfType<BlockSyntax>() )
		{
			foreach ( var statement in block.Statements )
			{
				if ( statement.Span.End > node.SpanStart ) break;
				if ( statement is not IfStatementSyntax { Statement: ReturnStatementSyntax, Condition: IsPatternExpressionSyntax guard } ) continue;
				if ( guard.Pattern is not ConstantPatternSyntax { Expression.RawKind: (int)SyntaxKind.NullLiteralExpression } ) continue;
				if ( guard.Expression is not InvocationExpressionSyntax call || call.Expression.ToString() != "TypeLibrary.GetType" ) continue;
				if ( call.ArgumentList.Arguments is [{ Expression: LiteralExpressionSyntax literal }] && matches( literal.Token.ValueText ) ) return true;
			}
		}
		return false;
	}

	// Each script type's file, and the names declared at the top level of any file (module variables)
	static Dictionary<string, string> Declarations( Dictionary<string, string> sources, out HashSet<string> topLevel )
	{
		var options = new CSharpParseOptions( LanguageVersion.CSharp14, Microsoft.CodeAnalysis.DocumentationMode.None, Microsoft.CodeAnalysis.SourceCodeKind.Script );
		var types = new Dictionary<string, string>( StringComparer.Ordinal );
		topLevel = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var (file, text) in sources )
		{
			var root = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText( text, options, file ).GetRoot();
			foreach ( var type in root.Members.OfType<BaseTypeDeclarationSyntax>() ) types.TryAdd( type.Identifier.ValueText, file );
			foreach ( var field in root.Members.OfType<FieldDeclarationSyntax>() )
				foreach ( var v in field.Declaration.Variables ) topLevel.Add( v.Identifier.ValueText );
			foreach ( var statement in root.Members.OfType<GlobalStatementSyntax>() )
				if ( statement.Statement is LocalDeclarationStatementSyntax local )
					foreach ( var v in local.Declaration.Variables ) topLevel.Add( v.Identifier.ValueText );
		}
		return types;
	}

	sealed record Published( ScriptModule Module, object Code );

	// The published module, or null when publication failed (its errors added to `errors`)
	static Published Publish( SuperuserEngine engine, Dictionary<string, string> sources, Dictionary<string, string> declarations, List<CompileProblem> errors )
	{
		var module = new ScriptModule( engine.Scripts, null, null, new ScriptAssemblyOptions
		{
			Name = "Sandbox.Game.Scripts",
			Wrappers = engine.Wrappers,
		}, "Sandbox.Game.Scripts" );
		var changes = sources.OrderBy( p => p.Key, StringComparer.Ordinal ).Select( p => ScriptFileChange.Add( ScriptDocument.Parse( p.Value, p.Key ) ) ).ToList();

		object code = null;
		try
		{
			// ApplyBatch in its two steps, so the prepared code stays reachable for the name check
			using var update = module.PrepareBatch( changes, default );
			code = Get( Get( update, "State" ), "Code" );
			try { typeof( ScriptModule ).GetMethod( "ApplyUpdate", Instance ).Invoke( module, new object[] { update, default( CancellationToken ) } ); }
			catch ( TargetInvocationException e ) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture( e.InnerException ).Throw(); }
		}
		catch ( Exception e )
		{
			var frames = ScriptStackTrace.GetFrames( e );
			var codeName = (e as ScriptException)?.Code ?? "SCR_LOAD";
			if ( frames.Count == 0 ) errors.Add( new CompileProblem( "", 0, 0, codeName, e.Message ) );
			foreach ( var frame in frames ) errors.Add( new CompileProblem( frame.FilePath, frame.Line, frame.Column, codeName, e.Message ) );
			// Breen now includes unavailable declaration dependencies in Diagnostics.
			errors.AddRange( module.Diagnostics.Where( d => d.Severity == Severity.Error ).Select( From ) );
			return null;
		}

		var problems = module.Diagnostics.Where( d => d.Severity == Severity.Error ).Select( From ).ToList();
		if ( problems.Count > 0 ) { errors.AddRange( problems ); return null; }
		var invalid = engine.ValidateTypes( module.Types );
		foreach ( var (type, message) in invalid ) errors.Add( new CompileProblem( declarations.GetValueOrDefault( type.Name, "" ), 1, 1, "SCR_LOAD", message ) );
		if ( invalid.Count > 0 ) return null;
		return new Published( module, code );
	}

	static CompileProblem From( Diagnostic d ) => new( d.FilePath, d.Line, d.Column, d.Code, d.Message );

	// Breen compiles a name it can't resolve inside a method as a late-bound module name: it publishes, and a read
	// (LoadName) fails with SCR_NAME only when the line runs, while a write (StoreName) quietly makes a module-wide
	// variable that every instance shares (a field lost in an edit, a misspelt helper). Resolve each such name now, as
	// ScriptModule.ReadName would; `known` are the top-level variables and the types of files left out. Type
	// operations (`is T`, `as T`, casts, typed foreach and declarations) are late-bound too: a type that doesn't exist
	// (one the game removed) publishes and throws "Type 'T' is unavailable" when the line runs. Resolve each now, as
	// TypeOperationSite.Resolve does.
	static List<CompileProblem> UnresolvedNames( ScriptModule module, object code, HashSet<string> known )
	{
		var problems = new List<CompileProblem>();
		var runtime = typeof( ScriptModule ).GetProperty( "FileRuntime", Instance ).GetValue( module );
		var resolve = code.GetType().GetMethod( "ResolveReceiverType", Instance );
		var names = (string[])Get( code, "Names" );
		var constants = (Array)Get( code, "Constants" );
		var document = (ScriptDocument)Get( code, "Document" );
		var locate = typeof( ScriptDocument ).GetMethod( "LocateDiagnostic", Instance );
		var seen = new HashSet<(int, int)>();
		SourceSpan[] spans = null;
		var index = -1;
		void Report( string codeName, string message )
		{
			spans ??= (SourceSpan[])Get( code, "InstructionSpans" ) ?? (SourceSpan[])code.GetType().GetMethod( "ResolveDeferredSpans", Instance ).Invoke( code, null );
			var span = spans[index];
			if ( !seen.Add( (span.Start, span.Length) ) ) return;
			problems.Add( From( (Diagnostic)locate.Invoke( document, new object[] { new Diagnostic( codeName, Severity.Error, message, span ) } ) ) );
		}
		foreach ( var instruction in (Array)Get( code, "Instructions" ) )
		{
			index++;
			var op = Get( instruction, "Op" ).ToString();
			if ( op == "TypeOperation" )
			{
				if ( TypeProblem( constants.GetValue( (int)Get( instruction, "ConstantIndex" ) ), runtime ) is { } problem && !known.Any( t => problem.Contains( $"'{t}'" ) ) )
					Report( "SCR_TYPE", problem + " (fails when this line runs)" );
				continue;
			}
			var store = op is "StoreName" or "StoreNameBound";
			if ( !store && op is not ("LoadName" or "LoadModuleName") ) continue;
			var name = names[(int)Get( instruction, "Slot" )];
			if ( known.Contains( name ) || (!store && resolve.Invoke( code, new[] { runtime, instruction } ) != null) ) continue;
			Report( "SCR_NAME", store
				? $"Assignment to '{name}', which nothing declares: it makes a module-wide variable shared by every instance, not a field."
				: $"Name '{name}' is unavailable in this script module (fails when this line runs)." );
		}
		return problems;
	}

	// Why a type operation's type won't resolve when it runs, or null
	static string TypeProblem( object constant, object runtime )
	{
		var site = Get( constant, "payload" );
		if ( site is null || site.GetType().Name != "TypeOperationSite" ) return null;
		try
		{
			site.GetType().GetMethod( "Resolve", Instance ).Invoke( site, new[] { runtime } );
			return null;
		}
		catch ( TargetInvocationException e ) when ( e.InnerException is ScriptException failure )
		{
			return failure.Message;
		}
	}

	// A fresh publication has a single image. Breen now defers both binding and lowering
	// to GetBody, so scanning only the startup code misses all method-local names.
	static List<CompileProblem> BrokenBodies( ScriptModule module, HashSet<string> known )
	{
		var problems = new List<CompileProblem>();
		// Enter the published module once to synchronize its binding epoch. Do not
		// invoke any addon method, including constructors, with synthetic arguments.
		module.Run<int>( "return 0;", null );
		var image = Get( module, "OnlyImage" );
		if ( image is null )
		{
			if ( module.Types.Count > 0 ) problems.Add( new CompileProblem( "", 0, 0, "SCR_UNCHECKED", "Breen did not supply the published method image." ) );
			return problems;
		}
		var prepare = image.GetType().GetMethod( "GetBody", Instance );
		foreach ( var method in (Array)Get( image, "methods" ) )
		{
			if ( method is null ) continue;
			try
			{
				var body = prepare.Invoke( image, new[] { method } );
				if ( body is not null ) problems.AddRange( UnresolvedNames( module, body, known ) );
				else problems.Add( new CompileProblem( "", 0, 0, "SCR_UNCHECKED", $"Breen supplied no body for {method}." ) );
			}
			catch ( TargetInvocationException e ) when ( e.InnerException is ScriptException )
			{
				var inner = (ScriptException)e.InnerException;
				var frame = ScriptStackTrace.GetFrames( inner ).FirstOrDefault();
				problems.Add( new CompileProblem( frame?.FilePath ?? "", frame?.Line ?? 0, frame?.Column ?? 0, inner.Code, $"{inner.Message} (fails when this method first runs)" ) );
			}
		}
		return problems;
	}

	static object Get( object o, string name )
	{
		var type = o.GetType();
		if ( type.GetProperty( name, Instance ) is { } property ) return property.GetValue( o );
		return (type.GetField( name, Instance ) ?? throw new MissingMemberException( $"{type.FullName}.{name} not found: the installed Breen changed what this tool reaches into." )).GetValue( o );
	}
}
