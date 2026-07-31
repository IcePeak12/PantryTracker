import { cp, mkdir, readdir, rm } from 'node:fs/promises';
import { join } from 'node:path';

const source = join('node_modules', '@tabler', 'icons', 'categories', 'outline', 'Food');
const target = join('wwwroot', 'assets', 'tabler-food');

await rm(target, { recursive: true, force: true });
await mkdir(target, { recursive: true });

for (const entry of await readdir(source)) {
  if (entry.endsWith('.svg') && !entry.endsWith('-off.svg')) {
    await cp(join(source, entry), join(target, entry));
  }
}
