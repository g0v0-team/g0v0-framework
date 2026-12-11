// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using Xunit;
using VerifyIncremental = osu.Framework.SourceGeneration.Tests.Verifiers.CSharpMultiPhaseSourceGeneratorVerifier<osu.Framework.SourceGeneration.Generators.Dependencies.DependencyInjectionSourceGenerator>;

namespace osu.Framework.SourceGeneration.Tests.Dependencies
{
    public class DependencyInjectionMultiPhaseSourceGeneratorTests : AbstractGeneratorTests
    {
        protected override string ResourceNamespace => "DependencyInjection";

        // this function has support for the same test cases as DependencyInjectionSourceGeneratorTests.Check
        // but since the new verifier used here doesn't support creating nice diffs yet,
        // DependencyInjectionSourceGeneratorTests.Check is still preferred for now for single phase tests.
        [Theory]
        // Multi-phase tests:
        [InlineData("MultiPartialResolvedMember")]
        public void Check(string name)
        {
            GetTestSources(name,
                out (string filename, string content)[] commonSources,
                out (string filename, string content)[] sources,
                out (string filename, string content)[] commonGenerated,
                out (string filename, string content)[] generated
            );

            VerifyIncremental.Verify(commonSources, sources, commonGenerated, generated);
        }

        public static TheoryData<string, (int syntaxTargetCreated, int semanticTargetCreated, int emitHits)[]> CheckWithStatisticsData =>
            new TheoryData<string, (int syntaxTargetCreated, int semanticTargetCreated, int emitHits)[]>
            {
                {
                    "GeneratorCached", new[]
                    {
                        (2, 2, 2),
                        (0, 0, 0),
                    }
                },
                { "MultiPhasePartialCachedInterface", new[] {
                    (3, 3, 3),
                    // Semantic targets are recreated for all selected targets whenever the compilation changes:
                    // a single-partial class whose own syntax is unchanged can still depend on a declaration in a
                    // changed file (here, an interface gaining [Cached]), so caching its old semantic target would
                    // generate stale code. When the compilation is unchanged, nothing is recreated (see GeneratorCached).
                    (3, 3, 3),
                } },
            };

        [Theory]
        [MemberData(nameof(CheckWithStatisticsData))]
        public void CheckWithStatistics(string name, (int syntaxTargetCreated, int semanticTargetCreated, int emitHits)[] expectedStatistics)
        {
            GetTestSources(name,
                out (string filename, string content)[] commonSources,
                out (string filename, string content)[] sources,
                out (string filename, string content)[] commonGenerated,
                out (string filename, string content)[] generated
            );

            VerifyIncremental.Verify(commonSources, sources, commonGenerated, generated,
                test => test.AddStatisticsVerification(expectedStatistics));
        }
    }
}
