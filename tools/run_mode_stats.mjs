// node tools/run_mode_stats.mjs [feishu_logs directory]
// Reports player records. Two teammates can submit separate perspectives on a run.
import { createHash } from 'node:crypto';
import { createReadStream } from 'node:fs';
import { createInterface } from 'node:readline';
import { open, readdir } from 'node:fs/promises';
import { join } from 'node:path';
import { createGunzip } from 'node:zlib';

async function* files(directory) {
  for (const item of await readdir(directory, { withFileTypes: true })) {
    const path = join(directory, item.name);
    if (item.isDirectory()) yield* files(path);
    else if (item.isFile() && /\.jsonl(\.gz)?$/i.test(path)) yield path;
  }
}

const seen = new Set();
const groups = new Map();
let duplicates = 0, invalid = 0, failedFiles = 0;
for await (const file of files(process.argv[2] ?? 'feishu_logs')) {
  const handle = await open(file);
  const header = Buffer.alloc(2);
  try { await handle.read(header); }
  finally { await handle.close(); }
  const input = createReadStream(file);
  const stream = header.readUInt16BE() === 0x1f8b ? input.pipe(createGunzip()) : input;
  const lines = createInterface({ input: stream, crlfDelay: Infinity });
  try {
    for await (const line of lines) {
      if (!line.trim()) continue;
      let run;
      try { run = JSON.parse(line.trim()); }
      catch { invalid++; continue; }
      if (run?.source !== 'night-must-stay' || typeof run.isVictory !== 'boolean') {
        invalid++; continue;
      }
      delete run._received_at;
      const id = createHash('sha256').update(JSON.stringify(run)).digest('hex');
      if (seen.has(id)) { duplicates++; continue; }
      seen.add(id);
      // Numeric enum values changed across branches. Never guess a mode from a number.
      const mode = run.isCustomGame ? 'Custom'
        : !run.gameMode || /^\d+$/.test(run.gameMode) ? 'Unknown' : run.gameMode;
      const count = run.playerCount ?? run.team?.length;
      const party = count > 1 ? 'Multiplayer' : count === 1 ? 'Solo' : 'Unknown';
      const key = mode + '/' + party;
      const row = groups.get(key) ?? { group: key, wins: 0, losses: 0, abandoned: 0 };
      if (run.isAbandoned) row.abandoned++;
      else if (run.isVictory) row.wins++;
      else row.losses++;
      groups.set(key, row);
    }
  } catch (error) {
    if (!error.code?.startsWith('Z_')) throw error;
    failedFiles++;
  } finally {
    input.destroy();
  }
}
const rows = [...groups.values()].sort((a,b) => a.group.localeCompare(b.group));
for (const row of rows) {
  const completed = row.wins + row.losses;
  row.completedWinRate = completed ? row.wins / completed : null;
}
console.log(JSON.stringify({ records: seen.size, duplicates, invalid, failedFiles, rows }, null, 2));
