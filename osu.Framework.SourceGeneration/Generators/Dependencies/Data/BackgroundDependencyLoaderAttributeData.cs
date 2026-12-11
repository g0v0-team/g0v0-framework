// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using System;
using System.Collections;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace osu.Framework.SourceGeneration.Generators.Dependencies.Data
{
    public readonly struct BackgroundDependencyLoaderAttributeData : IEquatable<BackgroundDependencyLoaderAttributeData>
    {
        public readonly string MethodName;
        public readonly bool CanBeNull;
        public readonly ImmutableArray<BackgroundDependencyLoaderParameterData> Parameters;

        /// <summary>
        /// A statement rejecting this method's access modifier, when the reflection-based activator would reject it;
        /// <see langword="null"/> when the method is valid.
        /// </summary>
        public readonly string? InvalidAccessThrow;

        public BackgroundDependencyLoaderAttributeData(string methodName, bool canBeNull, ImmutableArray<BackgroundDependencyLoaderParameterData> parameters, string? invalidAccessThrow = null)
        {
            MethodName = methodName;
            CanBeNull = canBeNull;
            Parameters = parameters;
            InvalidAccessThrow = invalidAccessThrow;
        }

        public static BackgroundDependencyLoaderAttributeData FromMethod(IMethodSymbol method, AttributeData attributeData)
        {
            bool canBeNull = (bool)
                (attributeData.NamedArguments.SingleOrDefault(arg => arg.Key == "permitNulls").Value.Value
                 ?? attributeData.ConstructorArguments.ElementAtOrDefault(0).Value
                 ?? false);

            ImmutableArray<BackgroundDependencyLoaderParameterData>.Builder parameterBuilder = ImmutableArray.CreateBuilder<BackgroundDependencyLoaderParameterData>(method.Parameters.Length);

            foreach (var parameter in method.Parameters)
                parameterBuilder.Add(BackgroundDependencyLoaderParameterData.FromParameter(parameter));

            // Mirrors the check in BackgroundDependencyLoaderAttribute's reflection-based activator:
            // the loader method must be private. Static members are not considered by the reflection path.
            string? invalidAccessThrow = !method.IsStatic && method.DeclaredAccessibility != Accessibility.Private
                ? SyntaxHelpers.CreateAccessModifierThrowStatement(
                    "global::osu.Framework.Allocation.AccessModifierNotAllowedForLoaderMethodException",
                    method.DeclaredAccessibility,
                    $"{method.ContainingType?.Name}.{method.Name}")
                : null;

            return new BackgroundDependencyLoaderAttributeData(method.Name, canBeNull, parameterBuilder.MoveToImmutable(), invalidAccessThrow);
        }

        public bool Equals(BackgroundDependencyLoaderAttributeData other)
        {
            return MethodName == other.MethodName
                   && CanBeNull == other.CanBeNull
                   && Parameters.SequenceEqual(other.Parameters)
                   && InvalidAccessThrow == other.InvalidAccessThrow;
        }

        public override bool Equals(object? obj)
        {
            return obj is BackgroundDependencyLoaderAttributeData other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hashCode = MethodName.GetHashCode();
                hashCode = (hashCode * 397) ^ CanBeNull.GetHashCode();
                hashCode = (hashCode * 397) ^ StructuralComparisons.StructuralEqualityComparer.GetHashCode(Parameters);
                hashCode = (hashCode * 397) ^ (InvalidAccessThrow != null ? InvalidAccessThrow.GetHashCode() : 0);
                return hashCode;
            }
        }
    }
}
