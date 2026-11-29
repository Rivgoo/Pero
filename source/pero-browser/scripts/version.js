const fs = require('fs');
const path = require('path');
const { execSync } = require('child_process');

function tryGetLatestTag() {
  try {
    return execSync('git describe --tags --abbrev=0', {
      stdio: ['ignore', 'pipe', 'ignore']
    }).toString().trim();
  } catch {
    return null;
  }
}

function getCommitCount(tag) {
  try {
    const revSpec = tag ? `${tag}..HEAD` : 'HEAD';
    return execSync(`git rev-list ${revSpec} --count`, {
      stdio: ['ignore', 'pipe', 'ignore']
    }).toString().trim();
  } catch {
    return '0';
  }
}

function normalizeChromeVersion(rawTag, commitCount) {
  const cleaned = (rawTag || '0.2').replace(/^v/i, '');
  const parts = cleaned
    .split('.')
    .map(p => parseInt(p, 10))
    .filter(n => !Number.isNaN(n) && n >= 0);

  while (parts.length < 2) {
    parts.push(0);
  }

  const countNum = Math.max(0, parseInt(commitCount, 10) || 0);
  return `${parts[0]}.${parts[1]}.${countNum}`;
}

console.log('Starting browser extension versioning...');

const latestTag = tryGetLatestTag();
const commitCount = getCommitCount(latestTag);
const newVersion = normalizeChromeVersion(latestTag, commitCount);

console.log(`Latest tag: ${latestTag ?? '<none>'}`);
console.log(`Commits count: ${commitCount}`);
console.log(`New extension version: ${newVersion}`);

try {
  const manifestPath = path.join(__dirname, '..', 'public', 'manifest.json');
  const manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));

  manifest.version = newVersion;

  fs.writeFileSync(manifestPath, JSON.stringify(manifest, null, 2) + '\n');
  console.log('Successfully updated manifest.json!');
} catch (error) {
  console.error('Error updating manifest.json:', error);
  process.exit(1);
}
