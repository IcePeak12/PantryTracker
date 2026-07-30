import * as esbuild from 'esbuild';

const contexts = await Promise.all([
  esbuild.context({ entryPoints: ['assets/styles/index.css'], bundle: true, outfile: 'wwwroot/assets/app.css' }),
  esbuild.context({ entryPoints: ['assets/js/app.js'], bundle: true, format: 'esm', outfile: 'wwwroot/js/app.bundle.js' })
]);
await Promise.all(contexts.map(context => context.watch()));
console.log('PantryTracker assety jsou sledované. Ukončete pomocí Ctrl+C.');
