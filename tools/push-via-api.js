// push-via-api.js — Push a local directory to a GitHub repo via the Git Data API
// (used when direct git push is blocked by network; gh CLI auth is used).
// Usage: node push-via-api.js <localDir> <owner/repo> <branch> <commitMessage>
const { execSync } = require("child_process");
const fs = require("fs");
const path = require("path");

const [dirRaw, repo, branch, message] = process.argv.slice(2);
if (!dirRaw || !repo || !branch || !message) {
  console.error("Usage: node push-via-api.js <localDir> <owner/repo> <branch> <commitMessage>");
  process.exit(1);
}
const dir = winPath(dirRaw);

function gh(endpoint, opts = {}) {
  const args = ["api", endpoint];
  for (const [k, v] of Object.entries(opts)) {
    if (k === "-X") args.push("-X", v);
    else if (k === "--input") args.push("--input", v);
    else if (k === "--jq") args.push("--jq", v);
    else args.push("-f", `${k}=${v}`);
  }
  const cmd = `gh ${args.map(a => `"${a}"`).join(" ")}`;
  // 代理链路不稳：最多重试 4 次（1s/3s/6s 退避）
  let lastErr = null;
  for (let attempt = 0; attempt < 4; attempt++) {
    if (attempt > 0) {
      const backoff = [1000, 3000, 6000][attempt - 1];
      Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, backoff);
      process.stdout.write("r");
    }
    try {
      return execSync(cmd, { maxBuffer: 64 * 1024 * 1024 }).toString();
    } catch (e) {
      lastErr = e;
      const detail = (e.stderr && e.stderr.toString()) || e.message || "";
      // 422 等确定性错误不重试
      if (detail.includes("422")) break;
    }
  }
  const detail = (lastErr && lastErr.stderr && lastErr.stderr.toString()) || (lastErr && lastErr.message) || "";
  throw new Error(`gh api ${endpoint} failed: ${detail.slice(0, 500)}`);
}

// normalize git-bash style paths (/k/...) for Windows node
function winPath(p) {
  if (/^\/[a-z]\//.test(p)) {
    const drive = p[1].toUpperCase();
    return `${drive}:${p.slice(2)}`;
  }
  return p;
}

// 1. collect files (respect common excludes)
const EXCLUDE = new Set([".git", "bin", "obj", ".workbuddy", "msix-layout", "dist", "keys", ".vs"]);
const files = [];
(function walk(rel) {
  const full = path.join(dir, rel);
  for (const e of fs.readdirSync(full, { withFileTypes: true })) {
    if (EXCLUDE.has(e.name) && rel === "") continue;
    const r = rel ? `${rel}/${e.name}` : e.name;
    if (e.isDirectory()) {
      if (EXCLUDE.has(e.name)) continue;
      walk(r);
    } else {
      files.push(r.replace(/\\/g, "/"));
    }
  }
})("");
console.log(`Files to upload: ${files.length}`);

// 2a. If the repo is empty, seed an initial commit via Contents API
//     (Git Data API returns 409 on empty repositories)
let parentSha = null;
try {
  parentSha = gh(`repos/${repo}/git/ref/heads/${branch}`, { "--jq": ".object.sha" }).trim();
} catch { /* empty repo */ }

let seedFile = null;
if (!parentSha && files.length > 0) {
  seedFile = files.shift();
  const tmpSeed = path.join(require("os").tmpdir(), `seed_${Date.now()}.json`);
  fs.writeFileSync(tmpSeed, JSON.stringify({
    message: message + " (seed)",
    content: fs.readFileSync(path.join(dir, seedFile)).toString("base64"),
    branch,
  }));
  gh(`repos/${repo}/contents/${seedFile}`, { "-X": "PUT", "--input": tmpSeed, "--jq": ".commit.sha" });
  fs.unlinkSync(tmpSeed);
  parentSha = gh(`repos/${repo}/git/ref/heads/${branch}`, { "--jq": ".object.sha" }).trim();
  console.log(`Seeded initial commit with ${seedFile}: ${parentSha}`);
}

// 2b. create blobs
const treeItems = [];
for (const f of files) {
  const b64 = fs.readFileSync(path.join(dir, f)).toString("base64");
  const tmp = path.join(require("os").tmpdir(), `blob_${Date.now()}_${Math.random().toString(36).slice(2)}.json`);
  fs.writeFileSync(tmp, JSON.stringify({ content: b64, encoding: "base64" }));
  const sha = gh(`repos/${repo}/git/blobs`, { "-X": "POST", "--input": tmp, "--jq": ".sha" }).trim();
  fs.unlinkSync(tmp);
  treeItems.push({ path: f, mode: "100644", type: "blob", sha });
  process.stdout.write(".");
}
console.log(`\nBlobs created: ${treeItems.length}`);

// 3. create tree
const tmpTree = path.join(require("os").tmpdir(), `tree_${Date.now()}.json`);
fs.writeFileSync(tmpTree, JSON.stringify({ tree: treeItems }));
const treeSha = gh(`repos/${repo}/git/trees`, { "-X": "POST", "--input": tmpTree, "--jq": ".sha" }).trim();

// 4. base commit already resolved above
console.log(`Tree: ${treeSha}, parent: ${parentSha || "(none)"}`);

// 5. create commit
const commitBody = { message, tree: treeSha };
if (parentSha) commitBody.parents = [parentSha];
const tmpCommit = path.join(require("os").tmpdir(), `commit_${Date.now()}.json`);
fs.writeFileSync(tmpCommit, JSON.stringify(commitBody));
const commitSha = gh(`repos/${repo}/git/commits`, { "-X": "POST", "--input": tmpCommit, "--jq": ".sha" }).trim();

// 6. update/create ref
if (parentSha) {
  const tmpRef = path.join(require("os").tmpdir(), `ref_${Date.now()}.json`);
  fs.writeFileSync(tmpRef, JSON.stringify({ sha: commitSha, force: true }));
  gh(`repos/${repo}/git/refs/heads/${branch}`, { "-X": "PATCH", "--input": tmpRef, "--jq": ".object.sha" });
  fs.unlinkSync(tmpRef);
} else {
  const tmpRef = path.join(require("os").tmpdir(), `ref_${Date.now()}.json`);
  fs.writeFileSync(tmpRef, JSON.stringify({ ref: `refs/heads/${branch}`, sha: commitSha }));
  gh(`repos/${repo}/git/refs`, { "-X": "POST", "--input": tmpRef, "--jq": ".ref" });
  fs.unlinkSync(tmpRef);
}
console.log(`Pushed: ${repo}@${branch} -> ${commitSha}`);
