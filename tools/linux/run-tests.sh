#!/usr/bin/env bash
# Inside the container: the commit the repository at /repo is on, checked out in /work (a volume
# kept between runs, so cargo builds only what changed), and its tests run under a virtual screen.
# Each part's lines go to the log; a part that fails does not stop the rest.
set -u

# The editor's tests offer the engine's SDK as a NuGet source in ~/.nuget, which a volume keeps between
# runs; the folder it names is not kept, and a source that does not exist fails every restore after.
mkdir -p "$HOME/.local/share/AbyssEngine/Sdk"

checkout=/work/AbyssEngine
if [ ! -d "$checkout/.git" ]; then
    git clone --quiet /repo "$checkout"
fi
# A checkout left broken — a run stopped as it cloned, an object read through the shared folder as
# Windows wrote it — is cloned again, what cargo built kept beside it.
if ! { git -C "$checkout" fetch --quiet /repo HEAD && git -C "$checkout" reset --quiet --hard FETCH_HEAD; }; then
    echo "== the checkout could not be brought up to date: cloned again"
    mv "$checkout/rust/target" /work/target-kept 2>/dev/null
    rm -rf "$checkout"
    git clone --quiet /repo "$checkout"
    mv /work/target-kept "$checkout/rust/target" 2>/dev/null
fi
git -C "$checkout" clean --quiet -fdx -e rust/target -e '**/bin' -e '**/obj'
echo "== commit $(git -C "$checkout" log --oneline -1 | cut -c1-72)"

# What is changed and not committed yet, so a fix is tried before it is; new files are not.
if ! git -c core.safecrlf=false --no-optional-locks -C /repo diff --quiet HEAD; then
    git -c core.safecrlf=false --no-optional-locks -C /repo diff --binary HEAD | git -C "$checkout" apply --whitespace=nowarn
    echo "== with what is not committed: $(git -C "$checkout" diff --stat | tail -1)"
fi

failed=0
part() {
    local name=$1
    shift
    echo "== $name"
    if ! "$@"; then
        echo "== $name FAILED"
        failed=1
    fi
}

# Every part, or the C# project ABYSS_PROJECT alone, its tests ABYSS_FILTER says where it says any.
projects="Abyss.Core.Tests Abyss.Tooling.Tests Abyss.Editor.ViewModels.Tests Abyss.Editor.Gui.Tests Abyss.Editor.App.Tests Abyss.Game.Tests Abyss.SourceGenerators.Tests"
if [ -n "${ABYSS_PROJECT:-}" ]; then
    projects=$ABYSS_PROJECT
else
    cd "$checkout/rust"
    part "rust" cargo test --workspace --features abyss-core/editor
    # A game built with none of the engine's modules, as build.ps1 builds and plays it: its own target
    # folder, since the features differ.
    part "rust (player, no modules)" cargo clippy -p abyss-player --no-default-features --target-dir target/modules -- -D warnings
    part "rust (built game, no modules)" cargo test -p abyss-ffi --no-default-features --target-dir target/modules
fi

cd "$checkout"
for project in $projects; do
    part "$project" dotnet test "dotnet/tests/$project" --nologo ${ABYSS_FILTER:+--filter "$ABYSS_FILTER"}
done

echo "== done (failed=$failed)"
exit $failed
