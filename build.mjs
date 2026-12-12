import {build} from 'esbuild';
import {copyFile,mkdir,rm} from 'node:fs/promises';
await rm('out',{recursive:true,force:true});
await mkdir('out',{recursive:true});
await build({entryPoints:['ui/analyze-worker.ts'],outfile:'out/worker.js',minify:true,bundle:true,platform:'browser'});
await build({entryPoints:['ui/app.tsx'],outfile:'out/ui.js',minify:true,bundle:true,jsx:'automatic',platform:'browser',define:{'process.env.NODE_ENV':'"production"'}});
for(const file of ['index.html','style.css']) await copyFile('ui/'+file,'out/'+file);
for(const file of ['favicon.svg','sakura-transparent.svg']) await copyFile('assets/'+file,'out/'+file);
