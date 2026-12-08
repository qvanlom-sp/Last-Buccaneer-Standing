# Commodore's Rise

Commodore's Rise runs its single-player campaign in Blazor WebAssembly. Supabase stores captain accounts and the shared leaderboard.

## Run locally

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), then run the following from this folder. Open the local URL that the command prints.

```powershell
dotnet run --project Blackwake.csproj --urls http://127.0.0.1:5189
```

Local previews use the Supabase project configured in `wwwroot/leaderboard-config.json`. Players sign in before starting or resuming a campaign.

## Accounts and captain rankings

Enter a username of 1–64 characters and a four-digit game passkey on the main menu. **Continue** signs you in or creates a captain when the name is new. Each captain’s campaign stays in the browser where it was played. The public leaderboard shares each captain’s name, completion, days, and net worth. A new campaign replaces an unfinished entry as soon as it records a higher completion percentage. A completed entry is replaced by a faster victory. For victories on the same day, higher net worth wins.

**Net worth** includes Doubloons, every owned ship, mounted and reserve equipment counted once, each purchased upgrade level, and the crew aboard. Paid crew count at their hire costs. Free crew are valued at twice their Overall rating. The chart records campaign days and highlights raids, victories, defeats, retreats, and port revolts. Select a marker or log entry for details.

Winning records that run’s final day, completion, and net worth. The ship’s log and net-worth graph keep updating as you play. Rankings use browser-reported game stats and are intended for casual play.

## Play

1. Open the **Outfitter**. Pick a cannon or barricade from **Equipment**, then click a deck cell to place it. Drag mounted equipment to move it, or select its cell and use **Move equipment**. Hover over another deck tab while dragging to switch decks. Dropping on an occupied cell swaps the equipment, and gunners travel with their cannons. Pick a pirate card from **Crew**, then click a cannon to assign that gunner. **Unassign all** frees the crew while keeping their guns mounted. **Clear layout** returns every piece of equipment to reserve. Row and deck set the firing lane. Put barricades toward starboard, the attack side, to catch enemy rounds before they reach the guns behind them.
2. Select **Open port shop** when you dock. Every basecamp stocks cannons and barricades. Local recruits improve as you claim ports. In the **Outfitter**, assign gunners one at a time or use **Auto-assign** to fill empty cannons and upgrade weaker assignments. You can refit at port or at sea.
3. Switch owned ships at a basecamp. Larger ships have more space and hull but steer and sail more slowly. Hull and rigging upgrades add percentages to the active ship's base stats. Fitted gear carries to cells that exist on the new ship, and anything that no longer fits goes into reserve. If the crew exceeds the next ship’s capacity, choose which crewmates to release before switching.
4. On the **Sea chart**, click any highlighted tile to sail there and reveal the surrounding waters. Hover to preview the route and its move cost. The starting sloop gets 16 moves per day. Scroll to zoom, drag to pan, or choose a port from the **Port index** to locate it. Ports and overlords stay fixed across campaigns, while mobile encounters are shuffled.
5. Select **Engage in battle** or **Raid merchant** at a hostile location. Overlord encounters open on a portrait and introduction. Select **Begin battle** to start the fight. Manned cannons fire automatically. Use **W/S**, **↑/↓**, the steering controls, or a tap on the battlefield to line up your shots. Gates roll new positions and sizes each battle. The count gate makes **2–5 cannonballs** from each shot, the size gate scales hitboxes and damage by **1.25–2×**, the fire gate ignites shots, and the breakable shield gate blocks them.
6. Every encounter has its own deck layout and crew. Merchants carry valuable treasure chests with light defenses. Island batteries protect their land cannons and aim angled salvos at your ship. Dashed lines show the shot paths before the guns fire. Pirate crews range from aggressive broadsides to more protected layouts. Farther regions field larger grids, better gunners, and more protected equipment.
7. In harder fights, both sides hold fire at enemy hull thresholds while you dodge lightning, poison rounds, a kraken, or explosive barrels. If a skeleton crew arrives, shooting resumes once its two skiffs spawn. You can sink them individually.
8. Break a merchant's chests for doubloons and capture ports to set new basecamps. Secure each region by holding its port and defeating its overlord. Nassau starts under your flag. A later revolt affects taxes and territory without clearing a region's campaign objective. Retreat or defeat costs 20% of your pre-battle doubloons, rounded up, and returns you to your latest basecamp. Upgrades and merchant loot already recovered carry over. The ship starts each battle fully repaired.

The Atlantic campaign starts a new browser save. Its chart uses [Natural Earth coastline data](https://www.naturalearthdata.com/downloads/50m-physical-vectors/50m-land/). Real pirates and privateers from different eras appear together in a fictional campaign.

New captains start with 99 Doubloons. Nassau discounts the rapid-fire cannon, which reloads roughly twice as fast as roundshot and fires lighter rounds. Each port advertises its own discount in the Port Index and shop. Additional equipment costs more as your arsenal grows, and hull and rigging each have six upgrade levels. Gunners with a lower Overall rating misfire more often. A misfire spends the reload cycle without launching a projectile.

Shore batteries field stronger guns in higher-tier waters. Battle events scale with enemy difficulty through shorter warnings, wider or more frequent strikes, higher damage, and stronger skiffs. Blackbeard requires a galleon.

## Island taxes

Captured ports pay at the end of each day. Use **Taxes** to set each port's rate from 0% to 30%. New ports default to 9%. Daily revolt risk starts at 1% and rises with higher rates or nearby pirate crews. Ports pay half while their overlord remains active. The chart's **+n** badges show what each controlled port last paid.

A revolt stops that island's taxes, restores fog around it, and launches a rebel crew nearby. Reclaim the fort in an island battle to resume collections. Every revolt strengthens the island batteries and the new rebel crew.

Merchant ships and pirate crews move one tile when you end the day if an adjacent lane is open. They cross region boundaries and new ships arrive from the map edges, with merchants appearing more often. Pirate overlords hold their original waters.

## Music

Put new audio files in `wwwroot/music/` and add their display titles and filenames to `wwwroot/music/playlist.js`. Tracks play in list order, then repeat from the beginning. The music bar stays visible across the game and remembers volume and mute settings. If the browser blocks autoplay, the first game interaction or **Start music** starts the queue.

## Create the repository with GitHub Desktop

1. Open GitHub Desktop and sign in. Select **File → Add local repository** and choose the game folder containing `Blackwake.csproj`. If GitHub Desktop says the folder is not a Git repository, select **Create a repository** in that dialog and verify the displayed destination points to the existing game folder.
2. Review **Changes** and commit any game files that are still uncommitted.
3. If the repository has yet to be published, select **Publish repository**. For GitHub Pages on GitHub Free, clear **Keep this code private** only if you want the source published publicly. Select **Publish Repository**, then **Repository → View on GitHub**. [GitHub Desktop guide](https://docs.github.com/en/desktop/overview/creating-your-first-repository-using-github-desktop)

## Deploy to GitHub Pages

1. In the GitHub repository, open **Settings → Pages**. Under **Build and deployment**, set **Source** to **GitHub Actions**. The required workflow is already in `.github/workflows/pages.yml`. [GitHub Pages publishing source](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site)
2. Open **Actions → Deploy Commodore's Rise to GitHub Pages → Run workflow**, choose the default branch, and run it. This starts a fresh run after Pages is configured.
3. Once the deploy job succeeds, open its **github-pages** link. Push future commits to the default branch from GitHub Desktop to redeploy automatically.

The workflow publishes the Blazor static files. Relative URLs support hosting under the repository path. [Microsoft's Blazor GitHub Pages guide](https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/webassembly/github-pages?view=aspnetcore-10.0)

### Change the public play link

The default GitHub Pages link includes the repository name. Renaming this repository to `commodores-rise` under **Settings → General** would give it the default address `https://qvanlom-sp.github.io/commodores-rise/` after deployment. Use **Settings → Pages** to confirm the published address. GitHub redirects the old repository link, while the old Pages URL needs its own redirect. [GitHub repository rename guide](https://docs.github.com/en/repositories/creating-and-managing-repositories/renaming-a-repository)

Campaign saves are stored in the browser under the old Pages path. Before switching the public link, add a one-time migration that copies the old save into the new path’s storage for each signed-in captain. Supabase accounts and leaderboard entries already live in the same shared database.

### Enable shared accounts on the published site

1. Open the project’s **SQL Editor** in Supabase and run the SQL files in [the migrations folder](supabase/migrations) in filename order. If the leaderboard replay migration is already installed, run only the [unfinished progress migration](supabase/migrations/20261208000000_leaderboard_unfinished_progress.sql).
2. Set `projectUrl` and `publishableKey` in [leaderboard-config.json](wwwroot/leaderboard-config.json). GitHub Pages publishes this file as-is. Use the project's `sb_publishable_` key here. Keep database passwords and server-side keys out of the repository.
3. Rerun the Pages workflow after publishing the changes. The local preview and published game both call the configured Supabase project directly.

The database hashes passkeys and limits repeated sign-in attempts.
