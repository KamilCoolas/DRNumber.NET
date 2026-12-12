const root = new URL('./evidence/', import.meta.url);
const expanded = new URL('applications/', root);
const prefixes = { Double: 'double', Neumaier: 'neumaier', Decimal: 'decimal', Dr64: 'DR64', Dr128: 'DR128',
    Rational: 'BigInteger-rational', Gmp: 'GMP', Quad: 'binary128' };
const pretty = { double: 'Double', neumaier: 'Double + Neumaier', decimal: 'Decimal', DR64: 'DRNumber64',
    DR128: 'DRNumber128', 'BigInteger-rational': 'BigInteger rational', ERational: 'PeterO ERational', binary128: 'GCC binary128' };
const format = new Intl.NumberFormat('en', { maximumSignificantDigits: 5 });

const node = (tag, text, className) => {
    const element = document.createElement(tag);
    if (text !== undefined) element.textContent = text;
    if (className) element.className = className;
    return element;
};
const prettyName = (name) => pretty[name] ?? name;
const number = value => value === undefined || value === '' ? '—' : format.format(Number(value));
const bool = value => value === 'True' ? 'Yes' : 'No';

async function csv(base, path) {
    const response = await fetch(new URL(path, base));
    if (!response.ok) throw new Error('Could not load ' + path);
    // Repository validation restricts these CSVs to fields without quotes or embedded commas.
    const [header, ...records] = (await response.text()).trim().split(/\r?\n/).map(row => row.split(','));
    if (records.some(row => row.length !== header.length)) throw new Error('Invalid benchmark CSV: ' + path);
    return records.map(row => Object.fromEntries(header.map((key, index) => [key, row[index]])));
}

const files = [
    { base: root, label: 'Original competitive panel', environment: 'Linux x64 · Ryzen 7 9800X3D · .NET 10.0.16 · BenchmarkDotNet 0.15.8 · 1 launch',
        docs: 'docs/benchmarks/README.md', paths: ['competitive-accuracy.csv', 'competitive-prepared.csv', 'competitive-complete.csv', 'native-memory.csv'] },
    { base: expanded, label: 'Application panel · exact sum', environment: 'Linux x64 · Ryzen 7 9800X3D · .NET 10.0.16 · BenchmarkDotNet 0.15.8 · 2 launches',
        docs: 'docs/benchmarks/applications/README.md', paths: ['accuracy.csv', 'timings.csv', 'memory.csv', 'samples.csv', 'projections.csv', 'scaling.csv'] }
];

async function load(index) {
    const source = files[index];
    if (index === 1) {
        const [accuracy, timings, memory, scaling] = await Promise.all([...source.paths.slice(0, 3), 'scaling.csv']
            .map(path => csv(source.base, path)));
        return { accuracy, timings, memory, scaling };
    }
    const [accuracy, prepared, complete, memory] = await Promise.all(source.paths.map(path => csv(source.base, path)));
    const phaseRows = (rows, phase) => rows.map(row => ({ ...row, phase, task: row.Scenario, managed_bytes: row.bytes,
        method: prefixes[row.method.replace(/Prepared$|Full$/, '')] }));
    return { accuracy, timings: [...phaseRows(prepared, 'prepared'), ...phaseRows(complete, 'complete')], memory };
}

function select(text, entries, change) {
    const label = node('label', text);
    const field = node('select');
    for (const [id, name] of entries) field.add(new Option(name, id));
    field.addEventListener('change', change);
    label.append(field);
    return [label, field];
}

function renderTable(rows) {
    const wrap = node('div', undefined, 'table-wrap');
    const table = node('table');
    table.setAttribute('aria-label', 'Benchmark measurements and output accuracy');
    const labels = ['Method', 'Inputs exact', 'Result exact', 'Within 10⁻¹²', 'Normalized error', 'Median ns',
        'Managed B/op', 'Stored payload B', 'Native B/op'];
    const head = node('thead');
    const headings = node('tr');
    for (const label of labels) {
        const th = node('th', label);
        th.scope = 'col';
        headings.append(th);
    }
    head.append(headings);
    const body = node('tbody');
    for (const row of rows) {
        const line = node('tr');
        const th = node('th', prettyName(row.method));
        th.scope = 'row';
        line.append(th);
        for (const value of row.columns) line.append(node('td', value));
        body.append(line);
    }
    table.append(head, body);
    wrap.append(table);
    return wrap;
}

function renderChart(rows, logarithmic, metric) {
    const heading = node('h3', metric === 'storage' ? 'Retained operand payload' :
        metric === 'allocation' ? 'Managed allocation per operation' :
        'Median latency' + (logarithmic ? ' · log₁₀ scale' : ''));
    const chart = node('div');
    chart.append(heading);
    const key = { latency: 'latency', storage: 'payload', allocation: 'allocation' }[metric];
    const scale = value => logarithmic && metric === 'latency' ? Math.log10(1 + value) : value;
    const valid = rows.filter(row => Number.isFinite(row[key]));
    const max = Math.max(1, ...valid.map(row => scale(row[key])));
    for (const row of valid.sort((a, b) => a[key] - b[key])) {
        const line = node('div', undefined, 'chart-row');
        const track = node('div', undefined, 'track');
        track.setAttribute('aria-hidden', 'true');
        const bar = node('div', undefined, 'bar');
        bar.style.width = 100 * scale(row[key]) / max + '%';
        track.append(bar);
        line.append(node('span', prettyName(row.method)), track,
            node('span', number(row[key]) + (metric === 'latency' ? ' ns' : ' B'), 'math'));
        chart.append(line);
    }
    return chart;
}

function renderScaling(rows) {
    const section = node('section');
    section.append(node('h3', 'Shared-denominator scaling'),
        node('p', 'Diagnostic CLI sweep. Task mean, nanoseconds. Both axes use logarithmic spacing.', 'hint'));
    const canvas = node('canvas');
    canvas.width = 700;
    canvas.height = 310;
    canvas.style.width = '100%';
    canvas.setAttribute('aria-hidden', 'true');
    const chart = canvas.getContext('2d');
    const colors = getComputedStyle(document.documentElement);
    const series = ['DR64 fresh sum', 'DR128 fresh sum'];
    const values = rows.filter(row => series.includes(row.method));
    if (chart && values.length) {
        const points = values.map(row => ({ ...row, x: Math.log10(Number(row.elements)),
            y: Math.log10(Number(row.mean_ns_per_task)) }));
        const [minX, maxX] = [Math.min(...points.map(p => p.x)), Math.max(...points.map(p => p.x))];
        const [minY, maxY] = [Math.floor(Math.min(...points.map(p => p.y))), Math.ceil(Math.max(...points.map(p => p.y)))];
        const x = value => 60 + (value - minX) / (maxX - minX) * 605;
        const y = value => 264 - (value - minY) / (maxY - minY) * 230;
        chart.font = '14px system-ui';
        for (let tick = minY; tick <= maxY; tick++) {
            chart.fillStyle = colors.getPropertyValue('--text');
            chart.fillText('10^' + tick, 8, y(tick) + 4);
            chart.strokeStyle = colors.getPropertyValue('--line');
            chart.beginPath();
            chart.moveTo(60, y(tick));
            chart.lineTo(668, y(tick));
            chart.stroke();
        }
        for (const [index, method] of series.entries()) {
            const group = points.filter(p => p.method === method);
            chart.strokeStyle = colors.getPropertyValue(index === 0 ? '--accent' : '--bit-denominator');
            chart.lineWidth = 3;
            chart.setLineDash(index === 0 ? [] : [8, 4]);
            chart.beginPath();
            group.forEach((point, i) => {
                if (i === 0) chart.moveTo(x(point.x), y(point.y));
                else chart.lineTo(x(point.x), y(point.y));
            });
            chart.stroke();
            chart.fillStyle = chart.strokeStyle;
            chart.fillText(method, 75 + 165 * index, 18);
            if (index === 0) for (const point of group) chart.fillText(number(point.elements), x(point.x) - 13, 288);
        }
    }
    const details = node('details');
    details.append(node('summary', 'Scaling data table'));
    const table = node('table');
    const header = node('tr');
    for (const name of ['Elements', 'Method', 'Mean ns per task', 'Elements per second', 'Managed B per task'])
        header.append(node('th', name));
    const head = node('thead');
    head.append(header);
    table.append(head);
    const body = node('tbody');
    for (const row of values) {
        const line = node('tr');
        for (const text of [row.elements, row.method, row.mean_ns_per_task, row.elements_per_second, row.managed_bytes_per_task])
            line.append(node('td', text));
        body.append(line);
    }
    table.append(body);
    const wrap = node('div', undefined, 'table-wrap');
    wrap.append(table);
    details.append(wrap);
    section.append(canvas, details);
    return section;
}

export function renderBenchmarks(panel) {
    if (panel.dataset.loaded) return;
    panel.dataset.loaded = 'true';
    const header = node('h2', 'Published measurements');
    const environment = node('p', '', 'hint');
    const status = node('p', 'Loading evidence…', 'hint');
    status.setAttribute('role', 'status');
    const plots = node('div');
    const access = node('details');
    access.append(node('summary', 'Download evidence and reproduce the run'));
    const links = node('ul');
    access.append(links);
    let request = 0;
    let data;
    const [datasetLabel, dataset] = select('Dataset', files.map((item, index) => [String(index), item.label]), refresh);
    const [taskLabel, task] = select('Workload', [], update);
    const [phaseLabel, phase] = select('Phase', [['complete', 'Source to result'], ['prepared', 'Prepared arithmetic']], update);
    const [methodLabel, method] = select('Method', [], update);
    const chartOptions = [['log', 'Latency · logarithmic'], ['linear', 'Latency · linear'],
        ['storage', 'Operand payload'], ['allocation', 'Managed allocation']];
    const [chartLabel, chart] = select('Chart', chartOptions, update);
    const filters = node('div', undefined, 'filters');
    filters.append(datasetLabel, taskLabel, phaseLabel, methodLabel, chartLabel);
    panel.replaceChildren(header, status, environment, filters, plots, access);

    async function refresh() {
        const current = ++request;
        const index = Number(dataset.value);
        status.textContent = 'Loading evidence…';
        plots.replaceChildren();
        data = undefined;
        try {
            const loaded = await load(index);
            if (request !== current) return;
            data = loaded;
            chart.replaceChildren(...[...chartOptions, ...(data.scaling ? [['scaling', 'Scaling · DR64 and DR128']] : [])]
                .map(([id, name]) => new Option(name, id)));
            const source = files[index];
            environment.textContent = source.environment;
            task.replaceChildren(...Array.from(new Set(data.accuracy.map(row => row.task))).map(name => new Option(name, name)));
            method.replaceChildren(new Option('All methods', ''), ...Array.from(new Set(data.accuracy.map(row => row.method)))
                .map(name => new Option(prettyName(name), name)));
            links.replaceChildren();
            for (const [name, url] of [['Reproduction instructions', 'https://github.com/KamilCoolas/DRNumber.NET/blob/main/' + source.docs],
                ...source.paths.map(path => [path, new URL(path, source.base)])]) {
                const li = node('li');
                const anchor = node('a', name);
                anchor.href = url;
                li.append(anchor);
                links.append(li);
            }
            status.textContent = 'Recorded desktop measurements.';
            update();
        } catch (error) {
            if (request === current) status.textContent = error.message;
        }
    }

    function update() {
        if (!data) return;
        const rows = data.accuracy.filter(row => row.task === task.value && (!method.value || row.method === method.value))
            .map(row => {
                const timed = data.timings.find(t => t.task === row.task && t.method === row.method && t.phase === phase.value);
                const native = data.memory.find(m => m.task === row.task && m.method === row.method);
                const payload = row.operand_payload_bytes ?? row.retained_operand_payload_bytes;
                const nativeAllocation = native?.[phase.value + '_native_allocation_bytes'];
                return { method: row.method, latency: Number(timed?.median_ns), allocation: Number(timed?.managed_bytes),
                    payload: payload ? Number(payload) : NaN,
                    columns: [
                        (row.exact_operands ?? row.preserved_inputs) + '/' + (row.active_operands ?? row.input_count),
                        bool(row.exact_result), bool(row.tolerance_1e_12 ?? row.relative_tolerance_1e_12),
                        row.normalized_error || '—', number(timed?.median_ns), number(timed?.managed_bytes), number(payload), number(nativeAllocation)
                    ] };
            });
        if (chart.value === 'scaling') {
            plots.replaceChildren(renderScaling(data.scaling), renderTable(rows));
            return;
        }
        plots.replaceChildren(renderChart(rows, chart.value === 'log', ['log', 'linear'].includes(chart.value) ? 'latency' : chart.value),
            renderTable(rows));
    }
    refresh();
}
