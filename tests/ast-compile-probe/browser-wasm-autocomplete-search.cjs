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
const carouselCalls = [];
const carouselRoot = {
    className: '',
    children: [],
    appendChild(child) { this.children.push(child); child.parentElement = this; },
    closest() { return null; }
};
const carouselDocument = {
    createElement(tag) {
        return {
            tagName: tag,
            dataset: {},
            hidden: false,
            disabled: false,
            style: { cssText: '' },
            querySelectorAll() { return []; },
            setAttribute(name, value) { this.attributes ??= {}; this.attributes[name] = value; },
            removeAttribute(name) { if (this.attributes) delete this.attributes[name]; if (name === 'value') delete this.value; },
            addEventListener(name, handler) { this.handlers ??= {}; this.handlers[name] = handler; },
            appendChild(child) { (this.children ??= []).push(child); child.parentElement = this; }
        };
    }
};
const root = { children: [], querySelector() { return input; }, querySelectorAll() { return []; }, appendChild(child) { this.children.push(child); child.parentElement = this; }, replaceChildren(...children) { this.children = children; }, dispatchEvent() { formErrorEvents++; }, dataset: {} };
globalThis.CSS = { escape: value => value };
globalThis.document = { body: { appendChild() {} }, querySelector: () => input, getElementById: id => id === 'xpscript-app' ? root : null, createElement: tag => {
    const element = carouselDocument.createElement(tag);
    element.closest = () => null;
    if (tag === 'table') {
        element.createTHead = () => ({ insertRow() { const row = { children: [], appendChild(child) { this.children.push(child); child.parentElement = this; } }; (element.children ??= []).push(row); return row; } });
        element.createTBody = () => { const body = { rows: [], insertRow() { const row = { cells: [], handlers: {}, sectionRowIndex: this.rows.length, setAttribute() {}, classList: { toggle() {} }, addEventListener(name, handler) { this.handlers[name] = handler; }, insertCell() { const cell = { textContent: '' }; this.cells.push(cell); return cell; } }; this.rows.push(row); return row; } }; element.tBodies = [body]; return body; };
    }
    return element;
} };

let moduleSource = fs.readFileSync(modulePath, 'utf8')
    .replaceAll('export function ', 'function ')
    .replaceAll('applyLookupOptions(request,root);', 'globalThis.__xpsLastSearchRequest=request;applyLookupOptions(request,root);');
moduleSource += '\nglobalThis.setEventDispatcher = setEventDispatcher; globalThis.enableRemoteLookups = enableRemoteLookups; globalThis.createCarousel = createCarousel; globalThis.createListView = createListView; globalThis.renderForm = renderForm;';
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

    calls.length = 0;
    setEventDispatcher(async (token, value) => { carouselCalls.push([token, value]); return ''; });
    const carousel = createCarousel({ name: 'slides', type: 'Carousel', onChangeHandler: 'SlideChanged', carouselSources: ['one.png', 'two.png'] });
    const next = carousel.children.find(child => child.className === 'xps-carousel-next');
    await next.handlers.click();
    await next.handlers.click();
    if (carouselCalls.length !== 1 || carouselCalls[0][0] !== 'change:slides' || carouselCalls[0][1] !== '1')
        throw new Error('UICarousel.OnChange dispatch mismatch: ' + JSON.stringify(carouselCalls));
    console.log('BROWSER_WASM_CAROUSEL_CHANGE_INDEX_OK');
    calls.length = 0;
    const listView = createListView({
        name: 'people', type: 'ListView', multiSelect: true,
        onClick: 'PersonClicked', onDoubleClick: 'PersonOpened', onRightClick: 'PersonMenu',
        listViewColumns: ['name|Name'],
        listViewRows: [{ name: 'Ada' }, { name: 'Grace' }], selectedIndexes: []
    }, async (token, value) => { calls.push([token, value]); return ''; });
    const rows = listView.tBodies?.[0]?.rows ?? [];
    if (rows.length !== 2) throw new Error('Browser-WASM UIListView did not render both rows: ' + JSON.stringify({ children: listView.children?.length, tBodies: listView.tBodies?.length, rows: rows.length }));
    await rows[1].handlers.click({ ctrlKey: false, metaKey: false, preventDefault() {} });
    await rows[0].handlers.click({ ctrlKey: true, metaKey: false, preventDefault() {} });
    await rows[1].handlers.dblclick({ ctrlKey: false, metaKey: false, preventDefault() {} });
    await rows[0].handlers.contextmenu({ ctrlKey: false, metaKey: false, preventDefault() {} });
    const listPayloads = calls.map(([token, payload]) => [token, JSON.parse(payload)]);
    if (listPayloads.length !== 4 || listPayloads[0][0] !== 'click:people' || listPayloads[0][1].clickedIndex !== 1 || JSON.stringify(listPayloads[0][1].selectedIndexes) !== '[1]' || listPayloads[1][0] !== 'click:people' || listPayloads[1][1].clickedIndex !== 0 || JSON.stringify(listPayloads[1][1].selectedIndexes) !== '[1,0]' || listPayloads[2][0] !== 'doubleclick:people' || listPayloads[2][1].clickedIndex !== 1 || listPayloads[3][0] !== 'rightclick:people' || listPayloads[3][1].clickedIndex !== 0)
        throw new Error('Browser-WASM UIListView click/double-click/right-click payload mismatch: ' + JSON.stringify(listPayloads));
    console.log('BROWSER_WASM_LISTVIEW_POINTER_EVENTS_OK');
    root.children = [];
    renderForm(JSON.stringify({ fields: [{ name: 'styledCard', id: 'styledCard', type: 'Card', label: 'Styled', padding: 18, cornerRadius: 10, background: '#E8F0FF' }] }));
    const styledForm = root.children.find(child => child.className === 'xpscript-uiform');
    const styledCard = styledForm?.children?.flatMap(child => child.children ?? []).find(child => child.className === 'xpscript-uiform-container xpscript-uiform-card');
    if (!styledCard || styledCard.style.padding !== '18px' || styledCard.style.borderRadius !== '10px' || styledCard.style.backgroundColor !== '#E8F0FF')
        throw new Error('Browser-WASM Card appearance mismatch: ' + JSON.stringify(styledCard?.style));
    console.log('BROWSER_WASM_UI_CONTAINER_APPEARANCE_OK');
    root.children = [];
    renderForm(JSON.stringify({ fields: [
        { name: 'outerScroll', id: 'outerScroll', type: 'ScrollView', label: 'Outer', padding: 8 },
        { name: 'innerScroll', id: 'innerScroll', type: 'ScrollView', parentId: 'outerScroll', label: 'Inner', padding: 4 },
        { name: 'nestedText', id: 'nestedText', type: 'TextField', parentId: 'innerScroll', label: 'Nested' }
    ] }));
    const scrollForm = root.children.find(child => child.className === 'xpscript-uiform');
    const scrollNodes = [];
    const collectDescendants = node => {
        for (const child of node?.children ?? []) {
            if (child.className === 'xpscript-uiform-container xpscript-uiform-scrollview') scrollNodes.push(child);
            collectDescendants(child);
        }
    };
    collectDescendants(scrollForm);
    const outerScroll = scrollNodes.find(node => node.dataset?.componentId === 'outerScroll');
    const innerScroll = scrollNodes.find(node => node.dataset?.componentId === 'innerScroll');
    const hasDescendant = (parent, predicate) => (parent?.children ?? []).some(child => predicate(child) || hasDescendant(child, predicate));
    let innerAncestor = innerScroll?.parentElement;
    while (innerAncestor && innerAncestor !== outerScroll) innerAncestor = innerAncestor.parentElement;
    if (scrollNodes.length !== 2 || scrollNodes.some(node => node.style.maxHeight !== '20rem' || node.style.overflow !== 'auto') || innerAncestor !== outerScroll)
        throw new Error('Browser-WASM nested ScrollView bounds or parent attachment mismatch: ' + JSON.stringify({ count: scrollNodes.length, outerId: outerScroll?.dataset?.componentId, innerId: innerScroll?.dataset?.componentId, innerParent: innerScroll?.parentElement?.className, innerParentId: innerScroll?.parentElement?.dataset?.componentId, bounds: scrollNodes.map(node => ({ maxHeight: node.style.maxHeight, overflow: node.style.overflow })) }));
    console.log('BROWSER_WASM_NESTED_SCROLLVIEW_BOUNDS_OK');
    if (process.argv.includes('--button-result-only')) {
    const resultRoot = { children: [], dataset: {}, replaceChildren(...children) { this.children = children; }, appendChild(child) { this.children.push(child); child.parentElement = this; }, dispatchEvent(event) { this.lastEvent = event; } };
    globalThis.document.getElementById = id => id === 'xpscript-app' ? resultRoot : null;
    globalThis.CustomEvent = class { constructor(type, options) { this.type = type; this.detail = options?.detail; } };
    renderForm(JSON.stringify({ fields: [{ name: 'name', type: 'text', value: 'Alice' }], buttons: [{ name: 'complete', id: 'complete', label: 'Complete', result: 'custom-completion', siblingIndex: 0 }, { name: 'save', id: 'save', label: 'Save', onClick: 'SaveForm', siblingIndex: 1 }] }));
    const buttons = resultRoot.children.find(child => child.children?.some(item => item.tagName === 'button'))?.children ?? [];
    const complete = buttons.find(button => button.textContent === 'Complete');
    const save = buttons.find(button => button.textContent === 'Save');
    if (!complete?.handlers?.click || !save?.handlers?.click) throw new Error('Browser-WASM result fixture buttons did not render.');
    await complete.handlers.click();
    const result = JSON.parse(resultRoot.dataset.xpscriptResult || '{}');
    if (result.result !== 'custom-completion' || result.values?.name !== 'Alice' || resultRoot.lastEvent?.type !== 'xpscript:form-result')
        throw new Error('Browser-WASM custom button result mismatch: ' + JSON.stringify({ result, event: resultRoot.lastEvent }));
    console.log('BROWSER_WASM_CUSTOM_BUTTON_RESULT_AND_VALUES_OK');
    delete resultRoot.dataset.xpscriptResult;
    await save.handlers.click();
    if (resultRoot.dataset.xpscriptResult) throw new Error('Browser-WASM event button completed the form instead of dispatching its handler.');
    console.log('BROWSER_WASM_EVENT_BUTTON_DOES_NOT_COMPLETE_OK');
    return;
    }

    root.children = [];
    renderForm(JSON.stringify({ fields: [{ name: 'document', type: 'DocumentViewer', source: 'manual.pdf' }, { name: 'map', type: 'Map' }] }));
    const viewer = root.children.find(child => child.className === 'xpscript-uiform');
    const capabilities = viewer?.children?.map(wrapper => wrapper.children?.[0]) ?? [];
    if (capabilities.length !== 2 || capabilities.some(capability => capability?.className !== 'xpscript-uiform-capability-error' || capability.attributes?.role !== 'status') || capabilities[0].textContent !== 'Document viewing is not available in the Browser-WASM UIForm host.' || capabilities[1].textContent !== 'Map is not available in the Browser-WASM UIForm host.')
        throw new Error('Browser-WASM Map and DocumentViewer must expose clear status capability messages.');
    console.log('BROWSER_WASM_MAP_DOCUMENT_VIEWER_CAPABILITY_OK');

    root.children = [];
    renderForm(JSON.stringify({ fields: [
        { name: 'progress', type: 'ProgressBar', label: 'Progress', progressValue: 0.65, progressIndeterminate: false },
        { name: 'indeterminate', type: 'ProgressBar', label: 'Loading', progressValue: 0, progressIndeterminate: true },
        { name: 'activity', type: 'ActivityIndicator', label: 'Activity', activityRunning: false },
        { name: 'runningActivity', type: 'ActivityIndicator', label: 'Saving', activityRunning: true }
    ] }));
    const renderedForm = root.children.find(child => child.className === 'xpscript-uiform');
    const rendered = renderedForm?.children?.map(wrapper => wrapper.children?.[1] ?? wrapper.children?.[0]) ?? [];
    const [progress, indeterminate, activity, runningActivity] = rendered;
    if (progress?.tagName !== 'progress' || progress.value !== 0.65 || progress.attributes?.['aria-label'] !== 'Progress' ||
        indeterminate?.tagName !== 'progress' || Object.prototype.hasOwnProperty.call(indeterminate, 'value') ||
        activity?.attributes?.['aria-busy'] !== 'false' || activity.attributes?.['aria-valuetext'] !== 'Not running' || activity.className.includes('is-running') ||
        runningActivity?.attributes?.['aria-busy'] !== 'true' || runningActivity.attributes?.['aria-valuetext'] !== 'In progress' || !runningActivity.className.includes('is-running') ||
        !root.children.some(child => child.tagName === 'style' && child.textContent.includes('prefers-reduced-motion:reduce')))
        throw new Error('Browser-WASM ProgressBar or ActivityIndicator render state mismatch: ' + JSON.stringify({ rendered, rootChildren: root.children }));
    console.log('BROWSER_WASM_PROGRESS_ACTIVITY_RENDER_OK');
}

main().catch(error => { console.error(error); process.exitCode = 1; });
