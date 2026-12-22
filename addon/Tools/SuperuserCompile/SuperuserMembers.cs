using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Publication can leave a host call to be bound only when the line runs. Use Roslyn to identify the
// receiver and overload, not as the authority for visibility: that is the installed script resolver.
static class SuperuserMembers
{
	public static List<CompileProblem> Run( SuperuserEngine engine, Dictionary<string, string> sources, IReadOnlyList<Type> published )
	{
		// C# 14 prefers span extensions to Enumerable for arrays, unlike Breen. Include the short names
		// the scripts use from the resolver's catalog as well as the engine's global static members.
		var options = new CSharpParseOptions( LanguageVersion.CSharp13, DocumentationMode.None, SourceCodeKind.Regular );
		var usings = CSharpSyntaxTree.ParseText( "global using System; global using System.Collections.Generic; global using System.Linq; global using System.Threading.Tasks; global using Sandbox; "
			+ "global using System.Text; global using System.Threading; global using System.Text.Json.Nodes; global using System.IO; global using Sandbox.UI; global using Sandbox.Npcs; "
			+ $"global using static {engine.GlobalStatics.FullName};", options );
		var trees = sources.OrderBy( p => p.Key, StringComparer.Ordinal ).Select( p => CSharpSyntaxTree.ParseText( p.Value, options, p.Key ) ).ToList();
		var compilation = CSharpCompilation.Create( "Sandbox.Game.Scripts", trees.Append( usings ), engine.References(), new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary ) );
		var checker = new Checker( engine, published.ToDictionary( t => t.FullName, StringComparer.Ordinal ) );
		foreach ( var tree in trees ) checker.Visit( compilation.GetSemanticModel( tree ) );
		return checker.Problems;
	}

	sealed class Checker( SuperuserEngine engine, Dictionary<string, Type> scripts )
	{
		public List<CompileProblem> Problems { get; } = new();
		readonly Dictionary<(Type, bool), ILookup<string, MemberInfo>> members = new();
		readonly Dictionary<ITypeSymbol, Type> types = new( SymbolEqualityComparer.Default );
		SemanticModel model;

		public void Visit( SemanticModel semanticModel )
		{
			model = semanticModel;
			foreach ( var node in model.SyntaxTree.GetRoot().DescendantNodes() )
			{
				switch ( node )
				{
					case MemberAccessExpressionSyntax access:
						var owner = model.GetSymbolInfo( access.Expression ).Symbol;
						if ( model.GetSymbolInfo( access ).Symbol is INamespaceOrTypeSymbol ) break;
						Check( access, access.Name, owner as ITypeSymbol ?? model.GetTypeInfo( access.Expression ).Type, owner is ITypeSymbol,
							access.Expression is ThisExpressionSyntax or BaseExpressionSyntax );
						break;
					case MemberBindingExpressionSyntax binding:
						Check( binding, binding.Name, ConditionalReceiver( binding ) );
						break;
					case ElementAccessExpressionSyntax index:
						Index( index, model.GetTypeInfo( index.Expression ).Type );
						break;
					case ElementBindingExpressionSyntax index:
						Index( index, ConditionalReceiver( index ) );
						break;
					case ImplicitElementAccessSyntax index:
						Index( index, InitializerType( index ) );
						break;
					case InitializerExpressionSyntax collection when collection.IsKind( SyntaxKind.CollectionInitializerExpression ):
						Collection( collection );
						break;
					case InvocationExpressionSyntax invocation when model.GetTypeInfo( invocation.Expression ).Type is { TypeKind: TypeKind.Delegate } callback:
						if ( Clr( callback ) is not { } delegateType || !Bind( invocation.Expression, invocation.Expression, delegateType, "Invoke", false, Breen.Operation.Call, false, true ) )
							Unknown( invocation, $"Cannot determine delegate arguments for {callback}." );
						break;
					case BaseObjectCreationExpressionSyntax creation:
						// Breen constructs against the type, not an instance that doesn't exist yet.
						Check( creation, creation, model.GetTypeInfo( creation ).Type, isStatic: true );
						break;
					case ConstructorInitializerSyntax init when init.IsKind( SyntaxKind.BaseConstructorInitializer ):
						Check( init, init, model.GetEnclosingSymbol( init.SpanStart )?.ContainingType?.BaseType, inherited: true );
						break;
					case SimpleNameSyntax name when name.Parent is AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } assignment && assignment.Left == name:
						Check( name, name, InitializerType( name ) );
						break;
					case SimpleNameSyntax name when name.Parent is not (MemberBindingExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax or NameColonSyntax or NameEqualsSyntax or AttributeSyntax)
						&& !(name.Parent is MemberAccessExpressionSyntax parent && parent.Name == name):
						Bare( name );
						break;
				}
			}
		}

		// A collection initializer lowers to one implicit Add call per entry. Index initializers
		// instead contain ImplicitElementAccess nodes, checked as SetIndex by the regular walk.
		void Collection( InitializerExpressionSyntax collection )
		{
			var receiver = collection.Parent is AssignmentExpressionSyntax assignment ? assignment.Left : (ExpressionSyntax)collection.Parent;
			var owner = model.GetTypeInfo( receiver ).Type;
			if ( IsScript( owner ) ) return;
			var type = Clr( owner );
			foreach ( var entry in collection.Expressions )
			{
				var args = entry is InitializerExpressionSyntax tuple
					? tuple.Expressions.Select( ArgumentType ).ToArray() : new[] { ArgumentType( entry ) };
				if ( type is null || args.Any( t => t is null ) )
					Unknown( entry, $"Cannot resolve collection initializer Add on {owner}." );
				else Resolve( entry, new Breen.OperationRequest( type, Breen.Operation.Call, "Add", false, args ) );
			}
		}

		ITypeSymbol InitializerType( SyntaxNode target ) => target.Parent?.Parent?.Parent switch
		{
			BaseObjectCreationExpressionSyntax created => model.GetTypeInfo( created ).Type,
			AssignmentExpressionSyntax set => model.GetTypeInfo( set.Left ).Type,
			_ => null,
		};

		// scene?.GetSystem<T>()?.Flag: the inner conditional has the invocation as receiver.
		ITypeSymbol ConditionalReceiver( SyntaxNode node )
		{
			var conditional = node.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>( c => c.WhenNotNull.Span.Contains( node.Span ) );
			if ( conditional is null ) return null;
			var type = model.GetTypeInfo( conditional.Expression ).Type;
			return type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;
		}

		void Bare( SimpleNameSyntax name )
		{
			var info = model.GetSymbolInfo( name );
			var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
			if ( symbol is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.Constructor } ) return;
			if ( symbol is not (IPropertySymbol or IFieldSymbol or IEventSymbol or IMethodSymbol) )
			{
				// Missing bare calls have no symbol. Other unqualified missing names are checked
				// from Breen's own LoadName/StoreName instructions, not C#'s local scope rules.
				if ( symbol != null || !Called( name ) ) return;
			}
			if ( info.Symbol != null && IsScript( symbol.ContainingType ) ) return;
			var owner = symbol?.IsStatic == true ? symbol.ContainingType : model.GetEnclosingSymbol( name.SpanStart )?.ContainingType;
			Check( name, name, owner, symbol?.IsStatic == true, inherited: true );
		}

		void Index( ExpressionSyntax at, ITypeSymbol receiver )
		{
			if ( receiver is IArrayTypeSymbol array )
			{
				// CLR array indexing is an intrinsic, not a property on System.Array.
				var indices = at.ChildNodes().OfType<BracketedArgumentListSyntax>().Single().Arguments;
				if ( indices.Count != array.Rank || indices.Any( a => !model.GetConversion( a.Expression ).IsImplicit || model.GetTypeInfo( a.Expression ).ConvertedType?.SpecialType is not
					(SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64) ) )
					Add( at, "Array indexing requires one integer index for each dimension." );
				return;
			}
			Check( at, at, receiver );
		}

		static bool Called( SyntaxNode at ) => at.Parent is InvocationExpressionSyntax call && call.Expression == at;

		void Check( SyntaxNode at, SyntaxNode token, ITypeSymbol receiver, bool isStatic = false, bool inherited = false )
		{
			var constructor = at is BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax;
			var index = at is ElementAccessExpressionSyntax or ElementBindingExpressionSyntax or ImplicitElementAccessSyntax;
			var name = constructor ? ".ctor" : index ? "this[]" : ((SimpleNameSyntax)token).Identifier.ValueText;
			var info = model.GetSymbolInfo( at );
			var member = info.Symbol;
			var candidate = member ?? info.CandidateSymbols.FirstOrDefault();
			if ( member is INamespaceOrTypeSymbol ) return;
			var write = at.Parent is AssignmentExpressionSyntax set && set.Left == at || at.Parent is PostfixUnaryExpressionSyntax
				|| at.Parent is PrefixUnaryExpressionSyntax prefix && (prefix.IsKind( SyntaxKind.PreIncrementExpression ) || prefix.IsKind( SyntaxKind.PreDecrementExpression ));
			var read = !write || !at.Parent.IsKind( SyntaxKind.SimpleAssignmentExpression );
			var call = Called( at );
			var operation = constructor ? Breen.Operation.Construct : index ? (write ? Breen.Operation.SetIndex : Breen.Operation.GetIndex)
				: call ? Breen.Operation.Call : write ? Breen.Operation.SetMember : Breen.Operation.GetMember;
			if ( receiver is null or IErrorTypeSymbol or ITypeParameterSymbol || receiver.TypeKind == TypeKind.Dynamic )
			{
				// An absent optional addon's code after its matching early return is unreachable.
				if ( receiver is IErrorTypeSymbol error && SuperuserCompiler.Guarded( at, n => n == error.Name ) ) return;
				Unknown( token, $"{operation} '{name}': cannot determine receiver type ({receiver})." );
				return;
			}
			if ( write && candidate is IPropertySymbol { SetMethod: null } && IsScript( candidate.ContainingType ) )
			{
				Add( token, $"{operation} '{name}' on {receiver}: property has no setter." );
				return;
			}
			if ( member != null && IsScript( member.ContainingType ) ) return;
			if ( member is null && (IsScript( candidate?.ContainingType ) || constructor && IsScript( receiver )) )
			{
				Unknown( token, $"{operation} '{name}' on {receiver}: unresolved script overload ({info.CandidateReason})." );
				return;
			}
			// `new S()` on a value type with no declared constructor zero-initializes it. There
			// is no .ctor member to ask for (verified in Breen on Physgun.GrabState).
			if ( constructor && receiver.IsValueType && member is IMethodSymbol { IsImplicitlyDeclared: true, Parameters.Length: 0 } ) return;
			if ( member is null && receiver.SpecialType == SpecialType.System_Object && !isStatic && candidate is null )
			{
				Unknown( token, $"{operation} '{name}': object receiver requires its run-time type." );
				return;
			}
			if ( !inherited && !IsScript( receiver ) && Clr( receiver ) is { } host && (call || index || constructor || write || member is not IMethodSymbol) )
			{
				if ( Bind( at, token, host, name, isStatic, operation, write, read ) ) return;
			}
			var extension = (candidate as IMethodSymbol)?.ReducedFrom;
			if ( extension != null )
			{
				receiver = extension.ContainingType;
				isStatic = true;
				inherited = false;
			}
			while ( IsScript( receiver ) ) receiver = receiver.BaseType;
			var type = Clr( receiver );
			if ( type is null )
			{
				Unknown( token, $"{operation} '{name}': cannot map {receiver} to a runtime type." );
				return;
			}
			var description = $"{operation} '{name}' on {type.Name}";
			if ( extension != null && !engine.Extensions.Contains( type ) )
			{
				Add( token, $"{description}: the engine does not register this extension type." );
				return;
			}
			var exposed = Members( type, inherited )[name];
			if ( !exposed.Any() )
			{
				Add( token, $"{description}: the script resolver exposes no such member." );
				return;
			}
			if ( member is null )
			{
				if ( info.CandidateReason is CandidateReason.OverloadResolutionFailure or CandidateReason.WrongArity or CandidateReason.StaticInstanceMismatch or CandidateReason.NotInvocable or CandidateReason.NotAVariable )
					Add( token, $"{description}: no matching exposed signature ({info.CandidateReason}); approved: {string.Join( "; ", exposed.Take( 4 ) )}." );
				else Unknown( token, $"{description}: resolver has candidates but binding failed ({info.CandidateReason})." );
				return;
			}
			foreach ( var approved in exposed )
			{
				bool Accessible( MethodInfo accessor ) => accessor != null && accessor.IsStatic == isStatic && (accessor.IsPublic || inherited && accessor.IsFamily);
				switch ( approved )
				{
					case MethodBase method when member is IMethodSymbol bound && method.IsStatic == isStatic:
						var target = (extension ?? bound).ConstructedFrom;
						if ( (method.IsGenericMethod ? method.GetGenericArguments().Length : 0) == target.Arity && Matches( method.GetParameters(), target.Parameters ) ) return;
						break;
					case PropertyInfo property when member is IPropertySymbol bound:
						if ( (!read || Accessible( property.GetMethod )) && (!write || Accessible( property.SetMethod )) && Matches( property.GetIndexParameters(), bound.Parameters ) ) return;
						break;
					case FieldInfo field when member is IFieldSymbol && field.IsStatic == isStatic && !(write && (field.IsLiteral || field.IsInitOnly)):
						return;
					case EventInfo ev when member is IEventSymbol && Accessible( at.Parent.IsKind( SyntaxKind.AddAssignmentExpression ) ? ev.AddMethod : ev.RemoveMethod ):
						return;
				}
			}
			Add( token, $"{description}: script resolver exposes no matching {(write ? "writable member" : "signature")} for {member}." );
		}

		bool Bind( SyntaxNode at, SyntaxNode token, Type type, string name, bool isStatic, Breen.Operation operation, bool write, bool read )
		{
			var args = at switch
			{
				_ when operation == Breen.Operation.Call && Called( at ) => ((InvocationExpressionSyntax)at.Parent).ArgumentList.Arguments,
				BaseObjectCreationExpressionSyntax creation => creation.ArgumentList?.Arguments ?? default,
				ElementAccessExpressionSyntax index => index.ArgumentList.Arguments,
				ElementBindingExpressionSyntax index => index.ArgumentList.Arguments,
				ImplicitElementAccessSyntax index => index.ArgumentList.Arguments,
				_ => default,
			};
			var generics = token is GenericNameSyntax generic ? generic.TypeArgumentList.Arguments.Select( a => Clr( model.GetTypeInfo( a ).Type ) ).ToArray() : Type.EmptyTypes;
			if ( generics.Any( t => t is null ) )
			{
				Unknown( token, $"Cannot resolve type arguments of {token}." );
				return true;
			}
			var types = args.Count == 0 && !write ? Type.EmptyTypes : new Type[args.Count + (write ? 1 : 0)];
			string[] names = null;
			for ( int i = 0; i < args.Count; i++ )
			{
				if ( args[i].RefKindKeyword.RawKind != 0 ) return false;
				if ( args[i].NameColon is { } colon ) (names ??= new string[types.Length])[i] = colon.Name.Identifier.ValueText;
				if ( ArgumentType( args[i].Expression ) is not { } argument ) return false;
				types[i] = argument;
			}
			if ( write )
			{
				types[^1] = read ? Clr( model.GetTypeInfo( at ).Type ) : ArgumentType( ((AssignmentExpressionSyntax)at.Parent).Right );
				if ( types[^1] is null ) return false;
			}
			if ( write && read )
			{
				var getter = operation == Breen.Operation.SetIndex ? Breen.Operation.GetIndex : Breen.Operation.GetMember;
				if ( !Resolve( token, new Breen.OperationRequest( type, getter, name, isStatic, types.AsSpan( 0, args.Count ) ) ) ) return true;
			}
			Resolve( token, new Breen.OperationRequest( type, operation, name, isStatic, types ) { GenericTypeArguments = generics, ArgumentNames = names } );
			return true;
		}

		bool Resolve( SyntaxNode token, in Breen.OperationRequest request )
		{
			try
			{
				if ( engine.Resolve( request, true ) != null ) return true;
				Add( token, $"{request.Operation} '{request.Name}' is unavailable on {request.TargetType.Name} for these arguments.{engine.Explain( request )}" );
			}
			catch ( Breen.ScriptException e )
			{
				Add( token, $"{request.Operation} '{request.Name}' on {request.TargetType.Name}: {e.Message}" );
			}
			return false;
		}

		Type ArgumentType( ExpressionSyntax expression )
		{
			var info = model.GetTypeInfo( expression );
			// Lambdas, method groups and null need the target type. For literals, use the proven
			// implicit constant conversion rather than losing the literal's value in a Type[] request.
			return Clr( info.Type is null || model.GetConversion( expression ).IsConstantExpression ? info.ConvertedType : info.Type );
		}

		// Compare the selected overload, not just the name or parameter count. The resolver returns closed
		// declaring types but open generic methods. Preserve method type parameter positions and byrefs.
		bool Matches( ParameterInfo[] actual, System.Collections.Immutable.ImmutableArray<IParameterSymbol> expected )
		{
			if ( actual.Length != expected.Length ) return false;
			for ( int i = 0; i < actual.Length; i++ )
			{
				var type = actual[i].ParameterType;
				if ( type.IsByRef != (expected[i].RefKind != RefKind.None) || !Matches( type.IsByRef ? type.GetElementType() : type, expected[i].Type ) ) return false;
			}
			return true;
		}

		bool Matches( Type actual, ITypeSymbol expected )
		{
			if ( !actual.ContainsGenericParameters ) return actual == Clr( expected );
			if ( actual.IsGenericParameter ) return expected is ITypeParameterSymbol param && param.Ordinal == actual.GenericParameterPosition;
			if ( actual.IsArray ) return expected is IArrayTypeSymbol array && array.Rank == actual.GetArrayRank() && Matches( actual.GetElementType(), array.ElementType );
			if ( expected is not INamedTypeSymbol named || !actual.IsGenericType || actual.GetGenericTypeDefinition() != Definition( named ) ) return false;
			var args = actual.GetGenericArguments();
			var symbols = Arguments( named );
			return args.Length == symbols.Length && args.Zip( symbols, Matches ).All( equal => equal );
		}

		ILookup<string, MemberInfo> Members( Type type, bool inherited )
		{
			if ( members.TryGetValue( (type, inherited), out var result ) ) return result;
			var list = new List<MemberInfo>();
			engine.Resolver.GetMembers( type, list );
			if ( inherited )
				for ( var t = type; t != null; t = t.BaseType ) engine.Resolver.GetBaseMembers( t, list );
			return members[(type, inherited)] = list.ToLookup( m => m is PropertyInfo p && p.GetIndexParameters().Length != 0 ? "this[]" : m.Name, StringComparer.Ordinal );
		}

		static bool IsScript( ITypeSymbol type ) => type != null && type.Locations.Any( l => l.IsInSource );

		Type Definition( INamedTypeSymbol named )
		{
			var fullName = named.MetadataName;
			for ( var t = named.ContainingType; t != null; t = t.ContainingType ) fullName = t.MetadataName + "+" + fullName;
			if ( named.ContainingNamespace is { IsGlobalNamespace: false } ns ) fullName = ns.ToDisplayString() + "." + fullName;
			return engine.Resolver.ResolveType( fullName ) ?? engine.FindType( fullName, named.ContainingAssembly?.Name );
		}

		static ITypeSymbol[] Arguments( INamedTypeSymbol type ) => type.ContainingType == null ? type.TypeArguments.ToArray()
			: Arguments( type.ContainingType ).Concat( type.TypeArguments ).ToArray();

		Type Clr( ITypeSymbol symbol )
		{
			if ( symbol is null or IErrorTypeSymbol ) return null;
			if ( types.TryGetValue( symbol, out var result ) ) return result;
			if ( IsScript( symbol ) ) result = scripts.GetValueOrDefault( symbol.MetadataName );
			else if ( symbol is IArrayTypeSymbol array && Clr( array.ElementType ) is { } element )
				result = array.Rank == 1 ? element.MakeArrayType() : element.MakeArrayType( array.Rank );
			else if ( symbol is INamedTypeSymbol named && Definition( named ) is { } definition )
			{
				if ( !named.IsGenericType ) result = definition;
				else
				{
					var args = Arguments( named ).Select( Clr ).ToArray();
					if ( args.All( t => t != null ) && definition.IsGenericTypeDefinition && args.Length == definition.GetGenericArguments().Length )
					{
						try { result = definition.MakeGenericType( args ); }
						catch ( ArgumentException ) { result = null; } // caller reports unresolved runtime types
					}
				}
			}
			return types[symbol] = result;
		}

		void Unknown( SyntaxNode node, string reason ) => Add( node, reason, "SCR_UNCHECKED" );

		void Add( SyntaxNode node, string message, string code = "SCR_MEMBER" )
		{
			var at = node.GetLocation().GetLineSpan();
			Problems.Add( new CompileProblem( at.Path, at.StartLinePosition.Line + 1, at.StartLinePosition.Character + 1, code, message ) );
		}
	}
}
