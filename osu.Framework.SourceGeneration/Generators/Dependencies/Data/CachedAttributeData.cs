// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace osu.Framework.SourceGeneration.Generators.Dependencies.Data
{
    public readonly struct CachedAttributeData : IEquatable<CachedAttributeData>
    {
        public readonly string? GlobalPrefixedTypeName;
        public readonly string? Name;
        public readonly string? PropertyName;

        /// <summary>
        /// A statement rejecting this member's access modifier, when the reflection-based activator would reject it;
        /// <see langword="null"/> when the member is valid.
        /// </summary>
        public readonly string? InvalidAccessThrow;

        public bool Equals(CachedAttributeData other)
        {
            return GlobalPrefixedTypeName == other.GlobalPrefixedTypeName && Name == other.Name && PropertyName == other.PropertyName && InvalidAccessThrow == other.InvalidAccessThrow;
        }

        public override bool Equals(object? obj)
        {
            return obj is CachedAttributeData other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hashCode = (GlobalPrefixedTypeName != null ? GlobalPrefixedTypeName.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (Name != null ? Name.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (PropertyName != null ? PropertyName.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (InvalidAccessThrow != null ? InvalidAccessThrow.GetHashCode() : 0);
                return hashCode;
            }
        }

        public CachedAttributeData(string? globalPrefixedTypeName, string? name, string? propertyName, string? invalidAccessThrow = null)
        {
            GlobalPrefixedTypeName = globalPrefixedTypeName;
            Name = name;
            PropertyName = propertyName;
            InvalidAccessThrow = invalidAccessThrow;
        }

        public static CachedAttributeData FromPropertyOrField(ISymbol symbol, AttributeData attributeData)
        {
            if (symbol is not IPropertySymbol && symbol is not IFieldSymbol)
                throw new InvalidOperationException("Cannot created cached attribute from a non-property/field symbol.");

            object? typeSymbolCandidate =
                attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "Type").Value.Value
                ?? attributeData.ConstructorArguments.ElementAtOrDefault(0).Value;
            string? globalPrefixedTypeName = SyntaxHelpers.GetGlobalPrefixedTypeName(typeSymbolCandidate as ITypeSymbol);

            string? name = (string?)
                (attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "Name").Value.Value
                 ?? attributeData.ConstructorArguments.ElementAtOrDefault(1).Value);

            return new CachedAttributeData(globalPrefixedTypeName, name, symbol.Name, getInvalidAccessThrow(symbol));
        }

        // Mirrors the checks in CachedAttribute's reflection-based member activator, in the same order:
        // a field must be private or readonly; a property needs a compiler-generated getter and a
        // compiler-generated private (or no) setter. Static members are not considered by the reflection path.
        private static string? getInvalidAccessThrow(ISymbol symbol)
        {
            if (symbol.IsStatic)
                return null;

            const string exception_type = "global::osu.Framework.Allocation.AccessModifierNotAllowedForCachedValueException";
            string memberDisplayName = $"{symbol.ContainingType?.Name}.{symbol.Name}";

            switch (symbol)
            {
                case IFieldSymbol field when field.DeclaredAccessibility != Accessibility.Private && !field.IsReadOnly:
                    return SyntaxHelpers.CreateAccessModifierThrowStatement(exception_type, field.DeclaredAccessibility, memberDisplayName);

                case IPropertySymbol property:
                    if (property.GetMethod == null || !SyntaxHelpers.IsAutoAccessor(property.GetMethod))
                        return SyntaxHelpers.CreateAccessModifierThrowStatement(exception_type, Accessibility.NotApplicable, memberDisplayName);

                    if (property.SetMethod != null)
                    {
                        if (property.SetMethod.DeclaredAccessibility != Accessibility.Private)
                            return SyntaxHelpers.CreateAccessModifierThrowStatement(exception_type, property.SetMethod.DeclaredAccessibility, $"{symbol.ContainingType?.Name}.set_{property.Name}");

                        if (!SyntaxHelpers.IsAutoAccessor(property.SetMethod))
                            return SyntaxHelpers.CreateAccessModifierThrowStatement(exception_type, Accessibility.NotApplicable, memberDisplayName);
                    }

                    return null;

                default:
                    return null;
            }
        }

        public static CachedAttributeData FromInterfaceOrClass(ITypeSymbol typeSymbol, AttributeData attributeData)
        {
            object typeSymbolCandidate =
                attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "Type").Value.Value
                ?? attributeData.ConstructorArguments.ElementAtOrDefault(0).Value
                ?? typeSymbol;

            string? globalPrefixedTypeName = SyntaxHelpers.GetGlobalPrefixedTypeName(typeSymbolCandidate as ITypeSymbol);

            string? name = (string?)
                (attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "Name").Value.Value
                 ?? attributeData.ConstructorArguments.ElementAtOrDefault(1).Value);

            return new CachedAttributeData(globalPrefixedTypeName, name, null);
        }
    }
}
