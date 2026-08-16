// Stamp the renamed electron.exe with the game's icon + version strings.
// Pure-JS PE editing via resedit — no wine, works from WSL.
//   node stamp_exe.mjs <exe> <ico> <buildHash>
// Modifying resources invalidates electron's Authenticode signature, so the
// certificate is stripped (ignoreCert) — the exe ships unsigned either way.
import fs from 'node:fs';
import * as ResEdit from 'resedit';

const [, , exePath, icoPath, buildHash] = process.argv;
if (!exePath || !icoPath) {
  console.error('usage: node stamp_exe.mjs <exe> <ico> <buildHash>');
  process.exit(2);
}

const exe = ResEdit.NtExecutable.from(fs.readFileSync(exePath), { ignoreCert: true });
const res = ResEdit.NtExecutableResource.from(exe);

const RT_GROUP_ICON = 14;
const groups = res.entries.filter((e) => e.type === RT_GROUP_ICON);
if (!groups.length) {
  console.error('no icon group found in exe');
  process.exit(1);
}
const ico = ResEdit.Data.IconFile.from(fs.readFileSync(icoPath));
ResEdit.Resource.IconGroupEntry.replaceIconsForResource(
  res.entries,
  groups[0].id,
  groups[0].lang,
  ico.icons.map((i) => i.data),
);

const viList = ResEdit.Resource.VersionInfo.fromEntries(res.entries);
const vi = viList.length ? viList[0] : ResEdit.Resource.VersionInfo.createEmpty();
const langKey = { lang: 1033, codepage: 1200 };
vi.setStringValues(langKey, {
  ProductName: 'Armory & Machine',
  FileDescription: 'Armory & Machine (offline desktop build)',
  CompanyName: 'republished with Uken Games’ permission',
  LegalCopyright: '© Uken Games. Republished free, with permission.',
  OriginalFilename: 'Armory & Machine.exe',
  InternalName: 'armory-and-machine',
  Comments: buildHash ? `webgl build ${buildHash}` : 'webgl build',
});
vi.setFileVersion(1, 0, 0, 0, 1033);
vi.setProductVersion(1, 0, 0, 0, 1033);
vi.outputToResourceEntries(res.entries);

res.outputResource(exe);
fs.writeFileSync(exePath, Buffer.from(exe.generate()));
console.log(`stamped ${exePath} (icon group ${groups[0].id}, ${ico.icons.length} icon sizes)`);
