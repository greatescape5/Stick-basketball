#!/bin/sh
# Builds the browser preview into Preview/dist, ready for any static host.
# Needs the .NET 8 SDK with: dotnet workload install wasm-tools
set -e
cd "$(dirname "$0")"
dotnet publish -c Release -o obj/site
rm -rf dist && mkdir -p dist/framework
cp obj/site/wwwroot/*.html obj/site/wwwroot/*.css obj/site/wwwroot/*.js dist/
cp obj/site/wwwroot/_framework/*.js obj/site/wwwroot/_framework/blazor.boot.json dist/framework/
node -e '
const fs = require("fs"), dir = "obj/site/wwwroot/_framework/", out = {};
for (const f of fs.readdirSync(dir)) if (/\.(dll|wasm)$/.test(f)) out[f] = fs.readFileSync(dir + f).toString("base64");
fs.writeFileSync("dist/runtime.json", JSON.stringify(out));'
echo "Built Preview/dist"
