# DRNumber Playground

The site executes the production DRNumber project through the .NET 10 WebAssembly SDK. The static interface starts one dedicated module worker on demand. The worker loads the real library and exposes a narrow interop surface. A separate exact rational reference checks the mathematical meaning of inputs and outputs. A single-document hash route supports reloads and direct links on repository-scoped GitHub Pages.

The footer reads the library informational version from the loaded assembly. The benchmark dashboard loads repository CSV files with recorded desktop measurements. Browser operands stay in the local worker.

## Build and launch

From the repository root with the pinned SDK:

```sh
dotnet workload restore playground/DRNumber.Playground/DRNumber.Playground.csproj
dotnet publish playground/DRNumber.Playground -c Release -o .artifacts/playground-publish
mkdir -p .artifacts/site
ln -sfn ../playground-publish/wwwroot .artifacts/site/DRNumber.NET
python3 -m http.server 8000 --bind 127.0.0.1 --directory .artifacts/site
```

Open [the locally served playground](http://127.0.0.1:8000/DRNumber.NET/#playground) to test the production subpath.

```sh
dotnet run --project playground/tests -c Release
node playground/tests/worker-client.mjs
node playground/tests/browser.mjs .artifacts/playground-publish/wwwroot
```

The browser harness uses Node 22 or newer and headless Chrome with the Chrome DevTools Protocol. The server and debug ports bind locally. Set `CHROME_BIN` if Chrome uses a different executable name. The harness covers the desktop (1440×900) and mobile (390×844) viewports, direct fragment URLs, refresh, asset loading, numeric examples, input limits and the original and expanded evidence datasets.

For the optional browser comparison and fault-injection suite, install the pinned
Playwright tooling separately from the website and run:

```sh
npm install --prefix .artifacts/browser-tools playwright@1.58.2
.artifacts/browser-tools/node_modules/.bin/playwright install firefox webkit
PLAYWRIGHT_MODULE="$PWD/.artifacts/browser-tools/node_modules/playwright" \
  node playground/tests/cross-browser.mjs .artifacts/playground-publish/wwwroot
```

The dependency is for tests only. Use its matching OS packages on a supported host.
The Chromium coverage uses the local Chrome binary. WebKit automation and the
Safari application are distinct. The suite measures HTTP response body bytes
with gzip when available and elapsed time through first interaction on loopback.
It injects a busy worker, a stalled startup, exceptions and a bounded test
WebAssembly memory allocation failure. Each case must recover with a real
DRNumber calculation. The worker protocol test separately rejects stale replies.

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

These are Playground controls. Dot-product growth accounting includes both stored lists before entering the accumulator. The worker is terminated on timeout or explicit cancellation, so the next request can start with a clean runtime. Moving to a different tool cancels any in-flight calculation. The linear-memory maximum does not include unrelated browser memory. Decimal display is rounded. Keys in the result table indicate when a mathematical fraction is exact and when it is too large to print.

Examples of input include `1/7`, `2^-900`, `1/7@568` and `0.1`. Select **System.Decimal source** or **Binary64 source** to use the exact finite value stored by that conventional type. The default **Exact text** source uses the exact decimal fraction.

## Hosting

[The Playground workflow](../.github/workflows/playground.yml) validates published static assets. It deploys only on a manual run with deployment selected on `main` and an exact approved commit SHA matching the workflow revision. Configure Pages to use GitHub Actions and set a required reviewer on the `github-pages` environment before an authorized first deployment. The build uses repository-relative paths, a hash route, and runtime-fingerprinted assets. Reloading revalidates the entry assets according to the host's HTTP cache policy. The workflow publishes a build artifact rather than committing generated assets.

The beta.3 Resource & Reliability Lab uses the existing WASM worker and the
library's bounded parser and controlled exact accumulator. It accepts both widths
and policies, invariant text, an editable comma-separated list of twelve limits,
and either a bounded parse or a controlled sum. The result distinguishes a
rejected prefix from a complete result. State bits are logical fraction bit
lengths. Cancellation stops and restarts the isolated worker, as in the other
modules. The default browser input and worker deadlines still apply.
