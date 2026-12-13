import { dotnet } from './_framework/dotnet.js';

const { getAssemblyExports, getConfig } = await dotnet.withDiagnosticTracing(false).create();
const { DRNumber: { Playground: { Program } } } = await getAssemblyExports(getConfig().mainAssemblyName);
self.postMessage({ version: Program.Version() });
self.onmessage = ({ data }) => {
    const { id, module, width, binary, operation, first, second } = data;
    self.postMessage({ id, result: JSON.parse(Program.Calculate(module, width, binary, operation, first, second)) });
};
