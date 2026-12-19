import { renderBenchmarks } from './benchmarks.js';
import { createWorkerClient } from './worker-client.mjs';

const $ = selector => document.querySelector(selector);
const node = (tag, text, className) => {
    const item = document.createElement(tag);
    if (text !== undefined) item.textContent = text;
    if (className) item.className = className;
    return item;
};
const modules = {
    number: { title: 'Number explorer', intro: 'Compare the exact source with its stored representation.', first: 'Value', value: '1/3',
        options: [['exact', 'Exact text'], ['decimal', 'System.Decimal source'], ['binary64', 'Binary64 source'], ['scaled', 'Scaled rational'], ['raw', 'Raw hexadecimal word']],
        presets: ['1/3', '1/7', '1/10', '22/7', '0.1', ['0.1 decimal', '0.1', 'decimal'], ['0.1 binary64', '0.1', 'binary64'], '2^900', '2^1100', '2^-900'] },
    bits: { title: 'Bit explorer', intro: 'Decode a raw word and toggle bits from most significant to least significant.',
        first: 'Hexadecimal word', value: '0x8392492492492493', presets: [
            ['Zero', 'zero'], ['Signed zero', 'signed-zero'], ['Rational zero', 'rational-zero'], ['Alias 2/6', 'alias'],
            ['Minimum positive', 'min'], ['Maximum finite', 'max'], ['Reserved exponent', 'reserved'], ['Zero denominator', 'invalid-ratio']] },
    arithmetic: { title: 'Arithmetic comparison', intro: 'Compare the source calculation with arithmetic on the stored operands.',
        first: 'Left operand', second: 'Right operand', value: '1/3', other: '1/7',
        options: [['add', 'Addition'], ['subtract', 'Subtraction'], ['multiply', 'Multiplication'], ['divide', 'Division'], ['remainder', 'Remainder']] },
    rounding: { title: 'Rounding explorer', intro: 'Both policies preserve exact values when possible. BestFraction compares both modes. Binary rounds inexact inputs on the binary grid.',
        first: 'Exact source', value: '1/7', presets: ['1/7', ['Closer rational · 64', '1000000000000000000000000000007/7000000000000000000000000000000', '', '64'],
            ['Even midpoint · 64', '3@-1074', '', '64'], ['Even midpoint · 128', '3@-16494', '', '128'],
            ['Rational boundary · 64', '1/7@58', '', '64'], ['Beyond boundary · 128', '1/7@569', '', '128']] },
    resource: { title: 'Resource & Reliability Lab', intro: 'Try explicit parsing and exact-state budgets. A rejected element leaves the previously accepted sum intact.',
        first: 'Invariant value or comma-separated operands', value: '1/7, 1/3, 1/11',
        second: 'Limits: input length, coefficient digits, numerator digits, denominator digits, exponent, parse bits, work, count, state numerator bits, state denominator bits, update bits, total state bits',
        other: '128,40,40,40,100,1024,2000000,16,128,128,256,256',
        options: [['sum', 'Controlled sum'], ['parse', 'Bounded parse']] },
    reduction: { title: 'Exact accumulation', intro: 'Compare sequential operators, exact accumulation on stored inputs and final fixed-width encoding.',
        first: 'Values, separated by commas', second: 'Dot-product factors, separated by commas', value: '2^900, 1/3, -1@900', other: '1, 1, 1',
        options: [['sum', 'Sum'], ['dot', 'Dot product']], presets: [['Cancellation', '2^900, 1/3, -1@900'],
            ['Reorder terms', '2^900, -1@900, 1/3'], ['Exact total exceeds width', '1, 2^-900']] }
};
const guides = {
    engineering: { title: 'Engineering', intro: 'Convert inches to millimetres using the exact factor 127/5.', first: 'Length in inches', value: '7/3',
        folder: 'Engineering', code: 'var mm = DRNumber128.FromFraction(7, 3) * DRNumber128.FromFraction(127, 5);' },
    finance: { title: 'Finance', intro: 'Settle three fractional charges together or individually in cents, with midpoint-to-even rounding.',
        first: 'Unit price', second: 'Quantity per charge', value: '0.05', other: '1/3', folder: 'Finance',
        code: 'var line = DRNumber128.FromFraction(5, 100) * DRNumber128.FromFraction(1, 3);\nvar invoice = line * DRNumber128.FromInt64(3);' },
    statistics: { title: 'Statistics', intro: 'Compute population variance for a small slice of the offset fixture.',
        first: 'Values, separated by commas', value: '4036000000000/1009, 4036000000001/1009, 4036000000002/1009',
        folder: 'Statistics', code: 'var x = new[] { DRNumber128.FromFraction(4036000000000, 1009),\n    DRNumber128.FromFraction(4036000000001, 1009), DRNumber128.FromFraction(4036000000002, 1009) };\nvar variance = Statistics128.PopulationVariance(x);' },
    geometry: { title: 'Geometry', intro: 'Evaluate the orientation of nearly collinear points, including the effect of rounding coordinates.',
        first: 'ax, ay, bx, by, cx, cy', value: '1099511627776, 1099511627776, 1099511627777, 1099511627777, 1099511627778, 1099511627778.00001',
        folder: 'Geometry', code: 'var o = DRNumber128.FromInt64(1L << 40);\nvar one = DRNumber128.One;\nvar two = DRNumber128.FromInt64(2);\nvar sign = Predicates.Orient2D(o, o, o + one, o + one, o + two,\n    o + two + DRNumber128.FromFraction(1, 100000));' },
    scientific: { title: 'Scientific computing', intro: 'Explore a scaled fraction near the upper representability boundary.',
        first: 'Scaled fraction', value: '1/7@568', folder: 'ScientificComputing',
        code: 'var n = System.Numerics.BigInteger.One << 568;\nvar v = DRNumber128.FromFraction(n, 7, Rounding.BestFraction);' },
    data: { title: 'Data processing', intro: 'Reduce a small collection on a common exact denominator.', first: 'Values, separated by commas',
        value: '1/1009, 2/1009, -1/1009', folder: 'DataProcessing',
        code: 'var sum = DRNumber128.Sum([DRNumber128.FromFraction(1, 1009),\n    DRNumber128.FromFraction(2, 1009), DRNumber128.FromFraction(-1, 1009)]);' }
};

const engine = createWorkerClient(
    () => new Worker(new URL('./worker.js', import.meta.url), { type: 'module' }),
    version => { $('#engine-status').textContent = 'DRNumber.NET ' + version + ' · Browser-local .NET WebAssembly'; }
);

function optionField(text, options, value) {
    const label = node('label', text);
    const field = node('select');
    for (const [id, caption] of options) field.add(new Option(caption, id));
    if (value) field.value = value;
    label.append(field);
    return [label, field];
}

function inputField(text, value, list) {
    const label = node('label', text);
    const field = node(list ? 'textarea' : 'input', undefined, 'math');
    field.value = value;
    field.maxLength = list ? 3088 : 192;
    field.autocomplete = 'off';
    field.spellcheck = false;
    label.append(field);
    return [label, field];
}

function presetWord(id, width) {
    const w = BigInt(width), rational = 1n << (w - 1n), sign = rational >> 1n;
    const field = width === 64 ? 28n : 58n;
    const mantissa = width === 64 ? 51n : 111n;
    const reserved = ((1n << (width === 64 ? 11n : 15n)) - 1n) << mantissa;
    const words = { zero: 0n, 'signed-zero': sign, 'rational-zero': rational | 1n, alias: rational | (2n << field) | 6n,
        min: 1n, max: reserved - 1n, reserved, 'invalid-ratio': rational | (1n << field) };
    return '0x' + words[id].toString(16).padStart(width / 4, '0');
}

function tool(container, id, guide) {
    const definition = (guide ? guides : modules)[id];
    const layout = node('div', undefined, 'workspace');
    const form = node('form', undefined, 'panel controls');
    form.append(node('h2', definition.title), node('p', definition.intro, 'hint'));
    const controls = node('div', undefined, 'control-row');
    const [widthLabel, width] = optionField('Width', [['64', '64 bit'], ['128', '128 bit']], id === 'bits' ? '64' : '128');
    const [policyLabel, policy] = optionField('Rounding policy', [['best', 'BestFraction'], ['binary', 'Binary']]);
    controls.append(widthLabel, policyLabel);
    if (id === 'bits' || id === 'rounding' || id === 'scientific') policyLabel.hidden = true;
    if (id === 'arithmetic' || id === 'engineering') widthLabel.hidden = true;
    form.append(controls);
    const [operationLabel, operation] = optionField(id === 'number' ? 'Source type' : 'Operation', definition.options ?? []);
    if (definition.options) form.append(operationLabel);
    const [firstLabel, first] = inputField(definition.first, definition.value, ['reduction', 'resource', 'statistics', 'geometry', 'data'].includes(id));
    form.append(firstLabel);
    let second;
    let scale;
    if (id === 'number') {
        const [scaleLabel, field] = inputField('Binary exponent', '0', false);
        field.maxLength = 6;
        field.inputMode = 'numeric';
        scale = field;
        scaleLabel.hidden = true;
        operation.addEventListener('change', () => { scaleLabel.hidden = operation.value !== 'scaled'; });
        form.append(scaleLabel);
    }
    if (definition.second) {
        const [label, field] = inputField(definition.second, definition.other, id === 'reduction');
        second = field;
        form.append(label);
        if (id === 'reduction') {
            label.hidden = true;
            operation.addEventListener('change', () => { label.hidden = operation.value !== 'dot'; });
        }
    }
    const presets = node('div', undefined, 'presets');
    for (const preset of definition.presets ?? []) {
        const [label, value, kind, presetWidth] = typeof preset === 'string' ? [preset, preset] : preset;
        const button = node('button', label);
        button.type = 'button';
        button.addEventListener('click', () => {
            if (presetWidth) width.value = presetWidth;
            first.value = id === 'bits' ? presetWord(value, Number(width.value)) : value;
            if (id === 'number') {
                operation.value = kind || 'exact';
                operation.dispatchEvent(new Event('change'));
            }
            form.requestSubmit();
        });
        presets.append(button);
    }
    if (presets.childElementCount) form.append(presets);
    const submit = node('button', 'Calculate', 'primary');
    submit.type = 'submit';
    const cancel = node('button', 'Cancel');
    cancel.type = 'button';
    cancel.hidden = true;
    cancel.addEventListener('click', () => engine.cancel());
    const controlsFooter = node('div', undefined, 'actions');
    controlsFooter.append(submit, cancel);
    form.append(controlsFooter);
    const result = node('section', undefined, 'panel result-area');
    const heading = node('h2', 'Result');
    const status = node('p', 'Calculate to inspect the result.', 'hint');
    status.setAttribute('role', 'status');
    const output = node('div');
    result.append(heading, status, output);
    if (guide) {
        const details = node('details');
        details.append(node('summary', 'C# example with the default inputs'), node('pre', definition.code));
        const copy = node('button', 'Copy C#');
        copy.type = 'button';
        copy.addEventListener('click', async () => {
            try { await navigator.clipboard.writeText(definition.code); status.textContent = 'C# copied.'; }
            catch { status.textContent = 'Clipboard unavailable. Select the code to copy it.'; }
        });
        const link = node('a', 'View the complete application sample ↗');
        link.href = 'https://github.com/KamilCoolas/DRNumber.NET/tree/main/samples/Applications/' + definition.folder;
        details.append(copy, node('p'));
        details.lastChild.append(link);
        result.append(details);
    }
    if (id === 'resource') {
        const details = node('details');
        const code = node('pre');
        const copy = node('button', 'Copy C#');
        copy.type = 'button';
        const generate = () => {
            const limits = second.value.split(',').map(x => x.trim());
            if (limits.length !== 12 || limits.some(x => !/^\d+$/.test(x) || Number(x) > 100000000)) return 'Enter twelve valid integer limits.';
            const type = 'DRNumber' + width.value;
            const rounding = 'Rounding.' + (policy.value === 'binary' ? 'Binary' : 'BestFraction');
            const text = JSON.stringify(first.value);
            const header = 'using System;\nusing DRNumber;\n\nvar parse = new DRNumberParseLimits(' + limits.slice(0, 7).join(', ') + ');\n';
            if (operation.value === 'parse') return header + 'var status = ' + type + '.TryParseBounded(' + text + ', parse, ' + rounding + ', out var value);\nConsole.WriteLine(status);';
            return header + 'var state = new ControlledExactAccumulator(new(' + limits.slice(7).join(', ') + '));\nint processed = 0;\nforeach (var text in ' + text + '.Split(\',\')) {\n    var status = ' + type + '.TryParseBounded(text, parse, ' + rounding + ', out var value);\n    if (status == DRNumberOperationStatus.Success) status = state.TryAdd(value);\n    if (status != DRNumberOperationStatus.Success) { Console.WriteLine(status); break; }\n    processed++;\n}\nConsole.WriteLine(processed);';
        };
        const refresh = () => { code.textContent = generate(); };
        form.addEventListener('input', refresh);
        form.addEventListener('change', refresh);
        copy.addEventListener('click', async () => {
            try { await navigator.clipboard.writeText(generate()); status.textContent = 'C# copied.'; }
            catch { status.textContent = 'Clipboard unavailable. Select the code to copy it.'; }
        });
        refresh();
        details.append(node('summary', 'Equivalent C#'), code, copy);
        result.append(details);
    }
    layout.append(form, result);
    container.replaceChildren(layout);
    if (id === 'bits') {
        width.addEventListener('change', () => { first.value = presetWord('min', Number(width.value)); });
    }

    let bitFocus;
    function showResults(values) {
        const { 'Bit fields': fields, ...rows } = values;
        const table = node('table', undefined, 'result-table');
        table.setAttribute('aria-label', 'Calculation results');
        const body = node('tbody');
        for (const [label, value] of Object.entries(rows)) {
            const row = node('tr');
            const head = node('th', label);
            head.scope = 'row';
            row.append(head, node('td', value));
            body.append(row);
        }
        table.append(body);
        output.replaceChildren(table);
        if (!fields) return;
        const visual = node('div', undefined, 'bits');
        let offset = 0;
        for (const field of fields.split('|')) {
            const [label, bits] = field.split(':');
            const group = node('div');
            group.dataset.field = label;
            group.append(node('div', label, 'field-label'));
            const strip = node('div', undefined, 'bit-strip');
            for (const bit of bits) {
                const index = Number(width.value) - 1 - offset++;
                const item = node(id === 'bits' ? 'button' : 'span', bit, 'bit' + (bit === '1' ? ' bit-on' : ''));
                if (id === 'bits') {
                    item.type = 'button';
                    item.setAttribute('aria-pressed', bit === '1');
                    item.setAttribute('aria-label', label + ' bit ' + index);
                    if (index === bitFocus) requestAnimationFrame(() => { if (item.isConnected) item.focus(); });
                    item.addEventListener('click', () => {
                        bitFocus = index;
                        const raw = BigInt(values['Input raw word']);
                        const flipped = raw ^ (1n << BigInt(index));
                        first.value = '0x' + flipped.toString(16).padStart(Number(width.value) / 4, '0');
                        form.requestSubmit();
                    });
                }
                strip.append(item);
            }
            group.append(strip);
            visual.append(group);
        }
        output.prepend(visual);
        bitFocus = undefined;
    }

    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (submit.disabled) return;
        submit.disabled = true;
        cancel.hidden = false;
        status.className = 'hint';
        status.textContent = 'Calculating…';
        try {
            const values = await engine.calculate({ module: guide ? 'guided' : id, width: Number(width.value),
                binary: policy.value === 'binary', operation: guide ? id : operation.value,
                first: operation.value === 'scaled' ? first.value + '@' + scale.value : first.value,
                second: second?.value ?? '' });
            if (values.Error) throw new Error(values.Error);
            showResults(values);
            status.textContent = 'Calculation complete.';
        } catch (error) {
            output.replaceChildren();
            status.textContent = error.message;
            status.className = 'error';
        } finally {
            submit.disabled = false;
            if (document.activeElement === cancel) submit.focus();
            cancel.hidden = true;
        }
    });
}

const theme = $('#theme');
function setTheme(value) {
    document.documentElement.dataset.theme = value;
    theme.textContent = value === 'dark' ? '☼' : '☾';
    theme.setAttribute('aria-label', 'Switch to ' + (value === 'dark' ? 'light' : 'dark') + ' theme');
}
try { setTheme(localStorage.getItem('drn-theme') || 'dark'); } catch { setTheme('dark'); }
theme.addEventListener('click', () => {
    const value = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
    setTheme(value);
    try { localStorage.setItem('drn-theme', value); } catch { /* optional preference */ }
});

function tabs(root, items, page, selected) {
    root.replaceChildren(...Object.entries(items).map(([id, definition]) => {
        const link = node('a', definition.title);
        link.href = '#' + page + '/' + id;
        if (id === selected) link.setAttribute('aria-current', 'page');
        return link;
    }));
}

function route() {
    const [path, subpage] = location.hash.slice(1).split('/');
    if (path === 'main') return;
    const name = ['overview', 'playground', 'benchmarks', 'applications', 'documentation'].includes(path) ? path : 'overview';
    for (const page of document.querySelectorAll('.page')) page.hidden = page.id !== name;
    for (const link of document.querySelectorAll('.top nav a')) {
        if (link.hash === '#' + name) link.setAttribute('aria-current', 'page');
        else link.removeAttribute('aria-current');
    }
    if (name === 'playground') {
        const module = Object.hasOwn(modules, subpage) ? subpage : 'number';
        tabs($('#module-nav'), modules, name, module);
        tool($('#play-tool'), module, false);
    } else if (name === 'applications') {
        const guide = Object.hasOwn(guides, subpage) ? subpage : 'engineering';
        tabs($('#guide-nav'), guides, name, guide);
        tool($('#guide-tool'), guide, true);
    } else if (name === 'benchmarks') {
        renderBenchmarks($('#benchmark-panel'));
    }
}
window.addEventListener('hashchange', () => {
    if (location.hash !== '#main') engine.cancel();
    route();
});
route();
