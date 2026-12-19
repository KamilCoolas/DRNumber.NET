#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
mode=(--verify-no-changes)
if [[ ${1:-} == --fix ]]; then mode=(); fi

# Check the maintained formatting scope.
dotnet format whitespace . --folder "${mode[@]}" --include \
    benchmarks/DRNumber.Benchmarks/{ApplicationPanel,IsolatedTiming,ResourceDiagnostics,ResourceControlPanel,ResourceParsingPanel,BatchWorkloads,Competitive,CompetitivePanel,GeneralFormatControl,RemainderWorkloads,CompleteWorkloads,DivisionFallbackDiagnostics,GenericMathWorkloads,LifecycleControls,LifecycleWorkloads,GcdDiagnostics,Program,RationalWorkloads,RetainedOperands,Workloads}.cs \
    tests/DRNumber.CompatibilityTests/Program.cs tests/DRNumber.PackageTests/Program.cs \
    tests/DRNumber.Tests/{BetaFuzzChecks,ResourceControlChecks,CertifiedTieChecks,ConsolidationChecks,ConversionTextChecks,DivisionChecks,ExactBatchChecks,GenericMathChecks,RationalArithmeticChecks,WideRoundingChecks}.cs src/DRNumber/{BinaryQuotient,BoundedParsing,ControlledExact,DRNumber64.GenericMath,DRNumber128.GenericMath,DRNumber64.GenericMathText,DRNumber128.GenericMathText,DRNumber64.Reductions,DRNumber128.Reductions,ExactBatch,ExactMoments,GenericMathConversion,GenericMathText,ScaledRemainder}.cs samples/{Quickstart,NativeAot}/Program.cs scripts/inspect-symbols.cs \
    samples/Applications playground/DRNumber.Playground playground/tests
