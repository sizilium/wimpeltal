import { dotnet } from "./_framework/dotnet.js";

const start = performance.now();
const runtime = await dotnet.withConfigSrc("blazor.boot.json").create();
const { Probe } = await runtime.getAssemblyExports("Worker.dll");
postMessage({ ready: performance.now() - start });
onmessage = ({data}) => {
    const start = performance.now();
    if (data.save) {
        const time = Probe.Open(new Uint8Array(data.save));
        postMessage({time, load: performance.now() - start});
    } else {
        const time = Probe.Advance(data.ticks);
        // Only transport overhead. A real renderer would still have to assemble this data.
        postMessage({time, cpu: performance.now() - start, buffer:data.buffer}, [data.buffer]);
    }
};
