#!/usr/bin/env bash
# Local preparation and explicit publication of the five MotionAI release assets.
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
die() { printf 'STOP: %s\n' "$*" >&2; exit 1; }
version=$(python3 -c 'import json; print(json.load(open("adapters/MotionAI.Unity/package.json"))["version"])')
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die 'Invalid release version'
tag=v$version
upmtag=upm-$tag
out="$PWD/dist/release-$tag"
head=$(git rev-parse HEAD)
assets=("MotionAI.Core.$version.nupkg" "MotionAI.StereoKit.$version.nupkg" "jp.takago.motionai.unity-$version.tgz" "MotionAI-MotionTester-$tag-arm64.apk" "MotionAI-LLMChat-$tag-arm64.apk")
clean() {
    [[ -z $(git status --porcelain --untracked-files=normal) ]] || die 'Commit reviewed changes first; working tree is not clean'
    # Fail if known private settings or signing files were accidentally tracked.
    if git ls-files | grep -Ei '(^|/)(settings(\.local)?\.json|avatar(\.local)?\.json|engine(\.local)?\.json|audio-setup-tts\.json|\.env(\..*)?|.*\.(keystore|jks)|.*\.pre-(dev8|v0920)\.bak)$' ; then
        die 'Private configuration or signing file is tracked'
    fi
}
verify() {
    [[ -f "$out/.source-commit" && $(cat "$out/.source-commit") == "$head" ]] || die 'Run prepare for this exact commit'
    for asset in "${assets[@]}"; do [[ -s "$out/$asset" ]] || die "Missing $asset"; done
    (cd "$out"; sha256sum -c SHA256SUMS) || die 'Prepared file checksum mismatch'
    python3 - "$head" "$version" "$out" <<'PY'
import hashlib,json,pathlib,sys,tarfile
commit,version,out=sys.argv[1:];root=pathlib.Path('dist/Unity')
manifest=json.loads((root/'Runtime/Plugins/MotionAI-DotNet/manifest.json').read_text())
assert manifest['core_commit']==commit, 'Stale Unity package'
assert json.loads((root/'package.json').read_text())['version']==version, 'Wrong UPM version'
with tarfile.open(pathlib.Path(out)/f'jp.takago.motionai.unity-{version}.tgz') as tar:
    members={m.name:m for m in tar.getmembers() if m.isfile()}
    files={f'package/{p.relative_to(root).as_posix()}':p for p in root.rglob('*') if p.is_file()}
    assert set(members)==set(files), 'UPM tree differs from prepared archive'
    for name,p in files.items():
        assert hashlib.sha256(tar.extractfile(members[name]).read()).digest()==hashlib.sha256(p.read_bytes()).digest(), 'UPM file changed: '+name
PY
}
case ${1:-} in
 prepare)
    [[ $# == 1 ]] || die 'Usage: publish.sh prepare'
    clean
    mkdir -p "$out"
    rm -f "$out/.source-commit"
    make audit && make test && make release && make apk && make llmchat-apk
    cp -- "dist/nuget/${assets[0]}" "dist/nuget/${assets[1]}" "dist/${assets[2]}" "$out/"
    cp -- samples/MotionTester.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.motiontester-Signed.apk "$out/${assets[3]}"
    cp -- samples/LLMChat.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.llmchat-Signed.apk "$out/${assets[4]}"
    (cd "$out"; sha256sum "${assets[@]}" > SHA256SUMS)
    printf '%s\n' "$head" > "$out/.source-commit"
    clean; verify
    printf 'Prepared %s (no push). Review device tests and asset rights before publishing.\n' "$out"
    ;;
 publish)
    [[ $# == 2 && $2 == --verified ]] || die 'Usage: publish.sh publish --verified (after device/asset-rights review)'
    clean; verify; make audit
    command -v gh >/dev/null && command -v rsync >/dev/null || die 'gh and rsync required'
    # Require the same expected GitHub repository for fetch and push.
    for remote in "$(git remote get-url origin)" "$(git remote get-url --push origin)"; do
        case "$remote" in https://github.com/takago/MotionAI-DotNet|https://github.com/takago/MotionAI-DotNet.git|git@github.com:takago/MotionAI-DotNet.git|ssh://git@github.com/takago/MotionAI-DotNet.git|ssh://github.com/takago/MotionAI-DotNet.git) ;; *) die 'Unexpected origin URL';; esac
    done
    gh auth status -h github.com
    git fetch origin --tags
    git merge-base --is-ancestor origin/main HEAD || die 'main is not a fast-forward'
    for t in "$tag" "$upmtag"; do
        if git show-ref --verify --quiet "refs/tags/$t"; then die "Tag already exists: $t; inspect release manually"; fi
    done
    work=$(mktemp -d)
    trap 'git worktree remove --force "$work/upm" >/dev/null 2>&1 || true; rmdir "$work" 2>/dev/null || true' EXIT
    git worktree add --detach "$work/upm" origin/upm
    rsync -a --delete --exclude='.git' dist/Unity/ "$work/upm/"
    git -C "$work/upm" add -A
    git -C "$work/upm" commit -m "Publish Unity package $tag"
    upmcommit=$(git -C "$work/upm" rev-parse HEAD)
    git tag -a "$tag" -m "Release $tag" "$head"
    git tag -a "$upmtag" -m "Unity package $tag" "$upmcommit"
    git push --atomic origin "$head:refs/heads/main" "$upmcommit:refs/heads/upm" "refs/tags/$tag" "refs/tags/$upmtag"
    paths=(); for asset in "${assets[@]}"; do paths+=("$out/$asset"); done
    gh release create "$tag" --repo takago/MotionAI-DotNet --verify-tag --latest --title "MotionAI-DotNet $tag" --generate-notes "${paths[@]}"
    ;;
 *) die 'Usage: publish.sh prepare | publish.sh publish --verified';;
esac
