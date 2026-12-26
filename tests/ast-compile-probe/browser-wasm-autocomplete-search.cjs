const fs = require('fs');

const modulePath = process.argv[2];
if (!modulePath) throw new Error('Generated Browser-WASM module path is required.');

const calls = [];
let formErrorEvents = 0;
const input = {
    value: 'needle',
    handlers: {},
    addEventListener(name, handler) { this.handlers[name] = handler; },
    setAttribute() {}
};
const root = { querySelector() { return input; }, dispatchEvent() { formErrorEvents++; }, dataset: {} };
globalThis.CSS = { escape: value => value };
globalThis.document = { body: { appendChild() {} }, querySelector: () => input, getElementById: () => null, createElement: () => ({ replaceChildren() {}, appendChild() {} }) };

let moduleSource = fs.readFileSync(modulePath, 'utf8')
    .replaceAll('export function ', 'function ')
    .replaceAll('applyLookupOptions(request,root);', 'globalThis.__xpsLastSearchRequest=request;applyLookupOptions(request,root);');
moduleSource += '\nglobalThis.setEventDispatcher = setEventDispatcher; globalThis.enableRemoteLookups = enableRemoteLookups;';
eval(moduleSource);

setEventDispatcher(async (token, value) => {
    calls.push([token, value]);
    if (token === 'search:product')
        return JSON.stringify({ fields: [{ name: 'product', options: [{ tag: 'Needle display', value: 'needle-value' }] }], buttons: [] });
    return JSON.stringify({ fields: [], buttons: [] });
});

async function main() {
    enableRemoteLookups({ fields: [{ name: 'product', onSearchHandler: 'FindProducts' }] }, root);
    await input.handlers.input();
    if (calls.length !== 1 || calls[0][0] !== 'search:product' || calls[0][1] !== 'needle')
        throw new Error('UIAutoComplete.OnSearch dispatch mismatch: ' + JSON.stringify(calls));
    const updatedProduct = globalThis.__xpsLastSearchRequest?.fields?.find(field => field.name === 'product');
    if (!updatedProduct || updatedProduct.options?.[0]?.value !== 'needle-value' || updatedProduct.options?.[0]?.tag !== 'Needle display')
        throw new Error('UIAutoComplete.OnSearch option state did not reach the Browser-WASM request: ' + JSON.stringify(globalThis.__xpsLastSearchRequest));
    console.log('BROWSER_WASM_ON_SEARCH_TOKEN_OK');
    console.log('BROWSER_WASM_ON_SEARCH_OPTIONS_OK');

    setEventDispatcher(async () => { throw new Error('fixture callback failure'); });
    await input.handlers.input();
    if (root.dataset.xpscriptError !== 'fixture callback failure' || formErrorEvents !== 1)
        throw new Error('Browser-WASM OnSearch error reporting mismatch: ' + JSON.stringify({ error: root.dataset.xpscriptError, formErrorEvents }));
    console.log('BROWSER_WASM_ON_SEARCH_ERROR_MESSAGE_OK');
    setEventDispatcher(async (token, value) => { calls.push([token, value]); return JSON.stringify({ fields: [], buttons: [] }); });

    calls.length = 0;
    enableRemoteLookups({ fields: [{ name: 'customer', dataSourceUrl: '/lookup' }] }, root);
    await input.handlers.input();
    await input.handlers.change();
    if (calls.length !== 2 || calls.some(call => call[0] !== 'change:customer'))
        throw new Error('Remote lookup change dispatch mismatch: ' + JSON.stringify(calls));
    console.log('BROWSER_WASM_REMOTE_CHANGE_TOKEN_OK');
}

main().catch(error => { console.error(error); process.exitCode = 1; });
