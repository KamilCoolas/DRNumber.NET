# DRNumber Playground

The site executes the production DRNumber project through the .NET 10 WebAssembly SDK. The static interface starts one dedicated module worker on demand. The worker loads the real library and exposes a narrow interop surface. A separate exact rational reference checks the mathematical meaning of inputs and outputs. A single-document hash route supports reloads and direct links on repository-scoped GitHub Pages.

The footer reads the library informational version from the loaded assembly. The benchmark dashboard loads repository CSV files with recorded desktop measurements. Browser operands stay in the local worker.

## Build and launch

From the repository root with the pinned SDK:

```sh
dotnet workload restore playground/DRNumber.Playground
dotnet publish playground/DRNumber.Playground -c Release -o .artifacts/playground-publish
mkdir -p .artifacts/site
ln -sfn ../playground-publish/wwwroot .artifacts/site/DRNumber.NET
python3 -m http.server 8000 --bind 127.0.0.1 --directory .artifacts/site
```

Open [the locally served playground](http://127.0.0.1:8000/DRNumber.NET/#playground) to test the production subpath.

```sh
dotnet run --project playground/tests -c Release
node playground/tests/browser.mjs .artifacts/playground-publish/wwwroot
```

The browser harness uses Node 22 or newer and headless Chrome with the Chrome DevTools Protocol. The server and debug ports bind locally. Set `CHROME_BIN` if Chrome uses a different executable name. The harness covers the desktop (1440×900) and mobile (390×844) viewports, direct fragment URLs, refresh, asset loading, numeric examples, input limits and the original and expanded evidence datasets.

## Browser input budgets

| Resource | Limit |
| --- | --- |
| Text per value | 192 characters |
| Digits per integer or significand | 80, excluding a leading sign |
| Absolute decimal / binary exponent | 1,500 / 16,600 |
| List shape | 16 values per list and 3,088 characters |
| Exact batch work estimate | 32,768 aggregate numerator and denominator bits per incoming source list and per combined stored operand set for reductions |
| Large exact fraction display | Up to 600 characters per displayed fraction, then report component sizes |
| Execution and concurrency | One request at a time, 20 seconds to start the worker, 2 seconds per calculation |
| Runtime linear memory | 32 MiB starting size, 128 MiB WebAssembly maximum |

These are Playground controls. Dot-product growth accounting includes both stored lists before entering the accumulator. The worker is terminated on timeout, so the next request can start with a clean runtime. The linear-memory maximum does not include unrelated browser memory. Decimal display is rounded. Keys in the result table indicate when a mathematical fraction is exact and when it is too large to print.

Examples of input include `1/7`, `2^-900`, `1/7@568` and `0.1`. Select **System.Decimal source** or **Binary64 source** to use the exact finite value stored by that conventional type. The default **Exact text** source uses the exact decimal fraction.

## Hosting

[The Playground workflow](../.github/workflows/playground.yml) validates published static assets. It deploys only on a manual run with deployment selected on `main`. Configure Pages to use GitHub Actions and set a required reviewer on the `github-pages` environment before an authorized first deployment. The build uses repository-relative paths, a hash route, and runtime-fingerprinted assets. Reloading revalidates the entry assets according to the host's HTTP cache policy. The workflow publishes a build artifact rather than committing generated assets.
