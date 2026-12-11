// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace osu.Framework.SourceGeneration.Generators.Dependencies.Data
{
    public readonly struct ResolvedAttributeData : IEquatable<ResolvedAttributeData>
    {
        public readonly string GlobalPrefixedTypeName;
        public readonly string PropertyName;

        public readonly string? GlobalPrefixedParentTypeName;
        public readonly string? CachedName;
        public readonly bool CanBeNull;

        /// <summary>
        /// A statement rejecting this property's setter, when the reflection-based activator would reject it
        /// (including when there is no setter to assign to); <see langword="null"/> when the property is valid.
        /// </summary>
        public readonly string? InvalidAccessThrow;

        public ResolvedAttributeData(string globalPrefixedTypeName, string propertyName, string? globalPrefixedParentTypeName, string? cachedName, bool canBeNull, string? invalidAccessThrow = null)
        {
            GlobalPrefixedTypeName = globalPrefixedTypeName;
            PropertyName = propertyName;

            GlobalPrefixedParentTypeName = globalPrefixedParentTypeName;

            CachedName = cachedName;
            CanBeNull = canBeNull;
            InvalidAccessThrow = invalidAccessThrow;

            // When a parent type exists, infer the property name if one is not provided
            if (globalPrefixedParentTypeName != null)
                CachedName ??= propertyName;
        }

        public static ResolvedAttributeData FromProperty(IPropertySymbol symbol, AttributeData attributeData)
        {
            object? parentTypeCandidate =
                attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "Parent").Value.Value
                ?? attributeData.ConstructorArguments.ElementAtOrDefault(0).Value;

            string? globalPrefixedParentTypeName = SyntaxHelpers.GetGlobalPrefixedTypeName(parentTypeCandidate as ITypeSymbol);

            string? name = (string?)
                (attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "Name").Value.Value
                 ?? attributeData.ConstructorArguments.ElementAtOrDefault(1).Value);

            bool canBeNull = (bool)
                (attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "CanBeNull").Value.Value
                 ?? attributeData.ConstructorArguments.ElementAtOrDefault(2).Value
                 ?? false);

            canBeNull |= symbol.NullableAnnotation == NullableAnnotation.Annotated;

            return new ResolvedAttributeData(SyntaxHelpers.GetGlobalPrefixedTypeName(symbol.Type)!, symbol.Name, globalPrefixedParentTypeName, name, canBeNull, getInvalidAccessThrow(symbol));
        }

        // Mirrors the checks in ResolvedAttribute's reflection-based activator: the setter must exist and be private.
        // An init-only setter is also rejected, as generated assignment code cannot invoke it (the reflection path
        // would accept a private init setter - a deliberate divergence, as there is no compilable generated form).
        // Static members are not considered by the reflection path.
        private static string? getInvalidAccessThrow(IPropertySymbol symbol)
        {
            if (symbol.IsStatic)
                return null;

            if (symbol.SetMethod == null)
            {
                string? containingTypeName = SyntaxHelpers.GetGlobalPrefixedTypeName(symbol.ContainingType);
                return containingTypeName == null
                    ? null
                    : SyntaxHelpers.CreatePropertyNotWritableThrowStatement(containingTypeName, symbol.Name);
            }

            if (symbol.SetMethod.DeclaredAccessibility != Accessibility.Private || symbol.SetMethod.IsInitOnly)
            {
                return SyntaxHelpers.CreateAccessModifierThrowStatement(
                    "global::osu.Framework.Allocation.AccessModifierNotAllowedForPropertySetterException",
                    symbol.SetMethod.DeclaredAccessibility,
                    $"{symbol.ContainingType?.Name}.{symbol.Name}");
            }

            return null;
        }

        public bool Equals(ResolvedAttributeData other)
        {
            return GlobalPrefixedTypeName == other.GlobalPrefixedTypeName
                   && PropertyName == other.PropertyName
                   && GlobalPrefixedParentTypeName == other.GlobalPrefixedParentTypeName
                   && CachedName == other.CachedName
                   && CanBeNull == other.CanBeNull
                   && InvalidAccessThrow == other.InvalidAccessThrow;
        }

        public override bool Equals(object? obj)
        {
            return obj is ResolvedAttributeData other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hashCode = GlobalPrefixedTypeName.GetHashCode();
                hashCode = (hashCode * 397) ^ PropertyName.GetHashCode();
                hashCode = (hashCode * 397) ^ (GlobalPrefixedParentTypeName != null ? GlobalPrefixedParentTypeName.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (CachedName != null ? CachedName.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ CanBeNull.GetHashCode();
                hashCode = (hashCode * 397) ^ (InvalidAccessThrow != null ? InvalidAccessThrow.GetHashCode() : 0);
                return hashCode;
            }
        }
    }
}
