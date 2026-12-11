// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using osu.Framework.SourceGeneration.Generators.Dependencies.Emitters;

namespace osu.Framework.SourceGeneration
{
    public static class SyntaxHelpers
    {
        public static InvocationExpressionSyntax CacheDependencyInvocation(string callerType, ExpressionSyntax objSyntax, string? asType, string? cachedName, string? propertyName)
        {
            ExpressionSyntax asTypeSyntax = asType == null
                ? SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)
                : SyntaxFactory.TypeOfExpression(SyntaxFactory.ParseTypeName(asType));

            LiteralExpressionSyntax cachedNameSyntax = cachedName == null
                ? SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)
                : SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(cachedName));

            LiteralExpressionSyntax memberNameSyntax = propertyName == null
                ? SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)
                : SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(propertyName));

            return SyntaxFactory.InvocationExpression(
                                    SyntaxFactory.MemberAccessExpression(
                                        SyntaxKind.SimpleMemberAccessExpression,
                                        SyntaxFactory.ParseTypeName("global::osu.Framework.Utils.SourceGeneratorUtils"),
                                        SyntaxFactory.IdentifierName("CacheDependency")))
                                .WithArgumentList(
                                    SyntaxFactory.ArgumentList(
                                        SyntaxFactory.SeparatedList(new[]
                                        {
                                            SyntaxFactory.Argument(SyntaxFactory.IdentifierName(DependenciesFileEmitter.LOCAL_DEPENDENCIES_VAR_NAME)),
                                            SyntaxFactory.Argument(TypeOf(callerType)),
                                            SyntaxFactory.Argument(objSyntax),
                                            SyntaxFactory.Argument(SyntaxFactory.IdentifierName(DependenciesFileEmitter.CACHE_INFO_PARAMETER_NAME)),
                                            SyntaxFactory.Argument(asTypeSyntax),
                                            SyntaxFactory.Argument(cachedNameSyntax),
                                            SyntaxFactory.Argument(memberNameSyntax)
                                        })));
        }

        public static InvocationExpressionSyntax GetDependencyInvocation(string callerType, string requestedType, string? name, string? parent, bool canBeNull, bool rebindBindables)
        {
            LiteralExpressionSyntax nameSyntax = name == null
                ? SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)
                : SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(name));

            ExpressionSyntax parentSyntax = parent == null
                ? SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)
                : SyntaxFactory.TypeOfExpression(SyntaxFactory.ParseTypeName(parent));

            LiteralExpressionSyntax canBeNullSyntax = canBeNull
                ? SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression)
                : SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression);

            LiteralExpressionSyntax rebindBindablesSyntax = rebindBindables
                ? SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression)
                : SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression);

            return SyntaxFactory.InvocationExpression(
                                    SyntaxFactory.MemberAccessExpression(
                                        SyntaxKind.SimpleMemberAccessExpression,
                                        SyntaxFactory.ParseTypeName("global::osu.Framework.Utils.SourceGeneratorUtils"),
                                        SyntaxFactory.GenericName("GetDependency")
                                                     .WithTypeArgumentList(
                                                         SyntaxFactory.TypeArgumentList(
                                                             SyntaxFactory.SeparatedList(new[]
                                                             {
                                                                 SyntaxFactory.ParseTypeName(requestedType)
                                                             })))))
                                .WithArgumentList(
                                    SyntaxFactory.ArgumentList(
                                        SyntaxFactory.SeparatedList(new[]
                                        {
                                            SyntaxFactory.Argument(SyntaxFactory.IdentifierName(DependenciesFileEmitter.DEPENDENCIES_PARAMETER_NAME)),
                                            SyntaxFactory.Argument(TypeOf(callerType)),
                                            SyntaxFactory.Argument(nameSyntax),
                                            SyntaxFactory.Argument(parentSyntax),
                                            SyntaxFactory.Argument(canBeNullSyntax),
                                            SyntaxFactory.Argument(rebindBindablesSyntax)
                                        })));
        }

        public static TypeOfExpressionSyntax TypeOf(string typeName)
            => SyntaxFactory.TypeOfExpression(SyntaxFactory.ParseTypeName(typeName));

        /// <summary>
        /// Whether the given accessor is compiler-generated (an auto-property accessor), mirroring the
        /// <c>[CompilerGenerated]</c> check performed by the reflection-based dependency activators.
        /// </summary>
        public static bool IsAutoAccessor(IMethodSymbol? accessor)
        {
            if (accessor == null)
                return false;

            foreach (var syntaxRef in accessor.DeclaringSyntaxReferences)
            {
                switch (syntaxRef.GetSyntax())
                {
                    case AccessorDeclarationSyntax accessorSyntax:
                        return accessorSyntax.Body == null && accessorSyntax.ExpressionBody == null;

                    case PropertyDeclarationSyntax propertySyntax when propertySyntax.ExpressionBody != null:
                        // expression-bodied property: its getter (if any) is not compiler-generated.
                        return false;

                    case ParameterSyntax:
                        // record positional parameter: the property and its accessors are synthesised.
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Formats a framework <c>AccessModifier</c> expression for the given Roslyn accessibility.
        /// </summary>
        /// <remarks>
        /// <see cref="Accessibility.ProtectedAndInternal"/> (private protected) maps to <c>None</c>, matching the
        /// reflection-based <c>GetAccessModifier</c>, which does not consider that combination.
        /// </remarks>
        public static string GetAccessModifierExpression(Accessibility accessibility)
        {
            const string prefix = "global::osu.Framework.Extensions.TypeExtensions.AccessModifier";

            return accessibility switch
            {
                Accessibility.Public => $"{prefix}.Public",
                Accessibility.Internal => $"{prefix}.Internal",
                Accessibility.Protected => $"{prefix}.Protected",
                Accessibility.ProtectedOrInternal => $"{prefix}.Protected | {prefix}.Internal",
                _ => $"{prefix}.None",
            };
        }

        /// <summary>
        /// Creates the source text of a statement throwing an access-modifier exception for a member whose
        /// accessibility the reflection-based activators would reject.
        /// </summary>
        public static string CreateAccessModifierThrowStatement(string exceptionGlobalTypeName, Accessibility accessibility, string memberDisplayName)
            => $"throw new {exceptionGlobalTypeName}({GetAccessModifierExpression(accessibility)}, \"{memberDisplayName}\");";

        /// <summary>
        /// Creates the source text of a statement throwing a <c>PropertyNotWritableException</c> for a
        /// <c>[Resolved]</c> property without a setter, which generated assignment code could not compile for.
        /// </summary>
        public static string CreatePropertyNotWritableThrowStatement(string globalPrefixedContainingTypeName, string propertyName)
            => $"throw new global::osu.Framework.Allocation.PropertyNotWritableException(typeof({globalPrefixedContainingTypeName}), \"{propertyName}\");";

        public static bool IsBackgroundDependencyLoaderAttribute(AttributeData? attribute)
            => IsBackgroundDependencyLoaderAttribute(attribute?.AttributeClass);

        public static bool IsResolvedAttribute(AttributeData? attribute)
            => IsResolvedAttribute(attribute?.AttributeClass);

        public static bool IsCachedAttribute(AttributeData? attribute)
            => IsCachedAttribute(attribute?.AttributeClass);

        public static bool IsLongRunningLoadAttribute(AttributeData? attribute)
            => IsLongRunningLoadAttribute(attribute?.AttributeClass);

        public static bool IsBackgroundDependencyLoaderAttribute(ITypeSymbol? type)
            => type != null && GetFullyQualifiedTypeName(type) == "osu.Framework.Allocation.BackgroundDependencyLoaderAttribute";

        public static bool IsResolvedAttribute(ITypeSymbol? type)
            => type != null && GetFullyQualifiedTypeName(type) == "osu.Framework.Allocation.ResolvedAttribute";

        public static bool IsCachedAttribute(ITypeSymbol? type)
            => type != null && GetFullyQualifiedTypeName(type) == "osu.Framework.Allocation.CachedAttribute";

        public static bool IsLongRunningLoadAttribute(ITypeSymbol? type)
            => type != null && GetFullyQualifiedTypeName(type) == "osu.Framework.Allocation.LongRunningLoadAttribute";

        public static bool IsIDependencyInjectionCandidateInterface(ITypeSymbol? type)
            => type != null && GetFullyQualifiedTypeName(type) == "osu.Framework.Allocation.IDependencyInjectionCandidate";

        public static string GetFullyQualifiedTypeName(ITypeSymbol type)
            => type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

        /// <summary>
        /// Returns a fully-qualified name for the supplied <paramref name="type"/>, with the <c>global::</c> prefix included.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Type keywords are not changed by this method, i.e. an <c>object</c> type symbol will be formatted to string as <c>object</c> rather than <c>System.Object</c>.
        /// </para>
        /// <para>
        /// This method does not return <see langword="null"/> if <paramref name="type"/> is not <see langword="null"/>.
        /// This cannot be expressed via <c>NotNullWhenNotNullAttribute</c> due to targeting .NET Standard 2.0.
        /// </para>
        /// </remarks>
        public static string? GetGlobalPrefixedTypeName(ITypeSymbol? type)
            => type?.ToDisplayString(fullyQualifiedFormatWithNullableAnnotations);

        private static SymbolDisplayFormat fullyQualifiedFormatWithNullableAnnotations { get; } =
            SymbolDisplayFormat.FullyQualifiedFormat
                               .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

        public static string GetFullyQualifiedSyntaxName(TypeDeclarationSyntax syntax)
        {
            StringBuilder sb = new StringBuilder();

            foreach (var node in syntax.AncestorsAndSelf())
            {
                switch (node)
                {
                    case NamespaceDeclarationSyntax ns:
                        sb.Append(ns.Name);
                        break;

                    case ClassDeclarationSyntax cls:
                        sb.Append(cls.Identifier.ToString());

                        if (cls.TypeParameterList != null)
                            sb.Append($"{{{string.Join(",", cls.TypeParameterList.Parameters.Select(p => p.Identifier.ToString()))}}}");
                        break;

                    default:
                        continue;
                }
            }

            return sb.ToString();
        }

        public static IEnumerable<ITypeSymbol> GetDeclaredInterfacesOnType(INamedTypeSymbol type)
        {
            foreach (var declared in type.Interfaces)
            {
                yield return declared;

                foreach (var nested in declared.AllInterfaces)
                    yield return nested;
            }
        }
    }
}
