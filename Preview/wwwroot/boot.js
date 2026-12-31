// Starts the .NET runtime that holds the game simulation. Its binaries are packed into runtime.json by build.sh,
// because many static hosts refuse to serve .dll files.
import { dotnet } from './framework/dotnet.js';

export async function boot() {
  const files = await (await fetch('./runtime.json')).json();
  const bytes = s => Uint8Array.from(atob(s), c => c.charCodeAt(0));
  const { getAssemblyExports, getConfig } = await dotnet
    .withResourceLoader((type, name) => files[name]
      ? Promise.resolve(new Response(bytes(files[name]), { headers: { 'Content-Type': name.endsWith('.wasm') ? 'application/wasm' : 'application/octet-stream' } }))
      : undefined)
    .create();
  return (await getAssemblyExports(getConfig().mainAssemblyName)).Bridge;
}
