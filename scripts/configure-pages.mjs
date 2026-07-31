import { copyFile, readFile, writeFile } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import path from 'node:path';

const publishRoot = path.resolve(process.argv[2] ?? 'artifacts/publish/wwwroot');
const repositoryName = process.env.REPOSITORY_NAME?.trim();
const customDomain = process.env.CUSTOM_DOMAIN?.trim();
const configuredBase = process.env.PAGES_BASE_PATH?.trim();
const supabaseUrl = process.env.SUPABASE_URL?.trim() ?? '';
const publishableKey = process.env.SUPABASE_PUBLISHABLE_KEY?.trim() ?? '';
const appName = process.env.APP_NAME?.trim() || 'PantryTracker – domácí zásoby';

if (!supabaseUrl || !publishableKey) throw new Error('SUPABASE_URL a SUPABASE_PUBLISHABLE_KEY jsou povinné.');
if (publishableKey.includes('service_role') || publishableKey.startsWith('sb_secret_')) throw new Error('Do klientského buildu nelze vložit privilegovaný Supabase klíč.');

let basePath = customDomain ? '/' : configuredBase || (repositoryName ? `/${repositoryName}/` : '/');
if (!basePath.startsWith('/')) basePath = `/${basePath}`;
if (!basePath.endsWith('/')) basePath = `${basePath}/`;

const indexPath = path.join(publishRoot, 'index.html');
const settingsPath = path.join(publishRoot, 'appsettings.json');
const manifestPath = path.join(publishRoot, 'manifest.webmanifest');
const serviceWorkerAssetsPath = path.join(publishRoot, 'service-worker-assets.js');
const publishedIndex = await readFile(indexPath, 'utf8');
if (publishedIndex.includes('#[.{fingerprint}]')) {
  throw new Error('Publikovaný index.html obsahuje nezpracovaný fingerprint. Spusťte dotnet publish bez --no-build.');
}
const index = publishedIndex.replace(/<base href="[^"]*"\s*\/>/, `<base href="${basePath}" />`);
const settings = JSON.parse(await readFile(settingsPath, 'utf8'));
settings.Supabase.Url = supabaseUrl;
settings.Supabase.PublishableKey = publishableKey;
const manifest = JSON.parse(await readFile(manifestPath, 'utf8'));
manifest.name = appName;

await writeFile(indexPath, index, 'utf8');
await writeFile(settingsPath, `${JSON.stringify(settings, null, 2)}\n`, 'utf8');
await writeFile(manifestPath, `${JSON.stringify(manifest, null, 2)}\n`, 'utf8');
await copyFile(indexPath, path.join(publishRoot, '404.html'));
await writeFile(path.join(publishRoot, '.nojekyll'), '', 'utf8');
if (customDomain) await writeFile(path.join(publishRoot, 'CNAME'), `${customDomain}\n`, 'utf8');

const serviceWorkerAssetsSource = await readFile(serviceWorkerAssetsPath, 'utf8');
const assetsMatch = serviceWorkerAssetsSource.match(/^self\.assetsManifest\s*=\s*({[\s\S]*})\s*;\s*$/);
if (!assetsMatch) throw new Error('service-worker-assets.js nemá očekávaný formát.');

const assetsManifest = JSON.parse(assetsMatch[1]);
for (const assetUrl of ['index.html', 'appsettings.json', 'manifest.webmanifest']) {
  const asset = assetsManifest.assets.find(candidate => candidate.url === assetUrl);
  if (!asset) continue;

  const content = await readFile(path.join(publishRoot, assetUrl));
  asset.hash = `sha256-${createHash('sha256').update(content).digest('base64')}`;
}

assetsManifest.version = createHash('sha256')
  .update(JSON.stringify(assetsManifest.assets))
  .digest('base64url')
  .slice(0, 8);
await writeFile(serviceWorkerAssetsPath, `self.assetsManifest = ${JSON.stringify(assetsManifest, null, 2)};\n`, 'utf8');

console.log(`Pages artifact configured for base path ${basePath}.`);
