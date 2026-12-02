#!/usr/bin/env fish
set -l project (status dirname)
set -l staging (mktemp -d)
or exit 1
if not gh auth status >/dev/null 2>&1
    echo "GitHub authentication is required: gh auth login"
    exit 1
end
for repo in AetherGotchi AetherGotchiDesigns
    if not gh repo view NeoGriever/$repo >/dev/null 2>&1
        gh repo create NeoGriever/$repo --public
        or exit 1
    end
    set -l visibility (gh repo view NeoGriever/$repo --json visibility --jq .visibility)
    or exit 1
    if test $visibility != PUBLIC
        echo "$repo must be public. Change its visibility on GitHub and rerun this script."
        exit 1
    end
    gh repo clone NeoGriever/$repo $staging/$repo
    or exit 1
    if test $repo = AetherGotchi
        rsync -a --exclude .git --exclude node_modules --exclude dist --exclude bin --exclude obj --exclude .venv --exclude .env --exclude DesignRepository --exclude .agents --exclude .codex --exclude .aws $project/ $staging/$repo/
        or exit 1
    else
        rsync -a $project/DesignRepository/ $staging/$repo/
        or exit 1
    end
    git -C $staging/$repo add -A
    or exit 1
    git -C $staging/$repo diff --cached --quiet
    if test $status -ne 0
        git -C $staging/$repo commit -m "Publish AetherGotchi project"
        or exit 1
        git -C $staging/$repo push -u origin HEAD
        or exit 1
    end
end
echo "Repositories published."
