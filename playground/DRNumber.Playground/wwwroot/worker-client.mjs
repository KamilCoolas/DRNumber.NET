export function createWorkerClient(openWorker, onVersion, { startupMs = 20000, computationMs = 2000 } = {}) {
    let worker;
    let ready = false;
    let active;
    let sequence = 0;

    function settle(request, error, result) {
        if (request !== active) return;
        clearTimeout(request.timer);
        active = undefined;
        if (error) request.reject(error);
        else request.resolve(result);
    }

    function stop(error) {
        const previous = worker;
        worker = undefined;
        ready = false;
        previous?.terminate();
        if (active) settle(active, error);
    }

    function dispatch(request) {
        clearTimeout(request.timer);
        request.timer = setTimeout(() => {
            if (request === active) stop(new Error('The calculation exceeded 2 seconds. The worker was stopped.'));
        }, computationMs);
        try {
            worker.postMessage({ ...request.data, id: request.id });
        } catch (error) { stop(error); }
    }

    function start(request) {
        const current = openWorker();
        worker = current;
        request.timer = setTimeout(() => {
            if (current === worker && !ready) stop(new Error('The numerical engine exceeded its 20-second startup deadline.'));
        }, startupMs);
        current.onmessage = ({ data }) => {
            if (worker !== current) return;
            if (!ready && typeof data?.version === 'string') {
                ready = true;
                onVersion(data.version);
                dispatch(request);
            } else if (ready && active && data?.id === active.id && Object.hasOwn(data, 'result')) {
                settle(active, undefined, data.result);
            }
        };
        current.onerror = event => {
            if (worker !== current) return;
            event.preventDefault?.();
            stop(new Error('The numerical worker failed. You can try the calculation again.'));
        };
        current.onmessageerror = () => {
            if (worker === current) stop(new Error('The numerical worker returned an unreadable response.'));
        };
    }

    return {
        calculate(data) {
            if (active) return Promise.reject(new Error('A calculation is already running.'));
            return new Promise((resolve, reject) => {
                const request = active = { data, id: ++sequence, resolve, reject };
                try {
                    if (ready) dispatch(request);
                    else start(request);
                } catch (error) { stop(error); }
            });
        },
        cancel() {
            if (active) stop(new Error('Calculation cancelled. The worker was stopped.'));
        }
    };
}
