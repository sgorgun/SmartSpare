// The Web Worker of the CSV check (#586, ADR 0037): it starts the app's own .NET runtime, the same _framework files the
// page loaded (from the browser's cache), and calls the [JSExport] method CsvCheckWorker.Check off the UI thread.
// Messages: { id, text, maxRows } in; { id, json } or { id, error } out.
import { dotnet } from '/_framework/dotnet.js';

let exportsReady = null;

function workerExports() {
    exportsReady ??= dotnet.create().then(({ getAssemblyExports }) => getAssemblyExports('SmartSpare.Web.Shared'));
    return exportsReady;
}

self.onmessage = async (event) => {
    const { id, text, maxRows } = event.data;
    try {
        const exports = await workerExports();
        const json = exports.SmartSpare.Web.Client.Workers.CsvCheckWorker.Check(text, maxRows);
        self.postMessage({ id, json });
    } catch (error) {
        self.postMessage({ id, error: String(error) });
    }
};
