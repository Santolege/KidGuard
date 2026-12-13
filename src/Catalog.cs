using System;
using System.Collections.Generic;
using System.Linq;

namespace KidGuard
{
    public class CatalogGame
    {
        public string Name, Files, Publisher;
        public bool WholePublisher;
        public CatalogGame(string name, string files, string publisher, bool whole)
        {
            Name = name; Files = files; Publisher = publisher; WholePublisher = whole;
        }
        public override string ToString() { return Name; }

        public AppRule ToRule(AppMode mode)
        {
            return new AppRule
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = Name,
                Mode = mode,
                UseFileName = true,
                FileName = Files,
                UseSignature = !Util.Empty(Publisher),
                Publisher = Publisher,
                WholePublisher = WholePublisher,
                Added = DateTime.Now
            };
        }
    }

    public class SiteCategory
    {
        public string Id;
        public string Name;
        public string NameEn;
        public string NameUk;
        public string Description;
        public string[] Domains;
        public string DisplayName { get { return L.En && !Util.Empty(NameEn) ? NameEn : (L.Uk && !Util.Empty(NameUk) ? NameUk : Name); } }
        public SiteCategory(string id, string name, string desc, string[] domains, string nameEn = null, string nameUk = null)
        {
            Id = id; Name = name; NameEn = nameEn; NameUk = nameUk; Description = desc; Domains = domains;
        }
    }

    /// <summary>Готовые списки популярных игр, лаунчеров и встроенная база игровых сайтов по категориям.</summary>
    public static class Catalog
    {
        public static readonly CatalogGame[] Games =
        {
            new CatalogGame("Steam (магазин игр) и игры Valve", "steam.exe; steamwebhelper.exe; cs2.exe; csgo.exe; dota2.exe", "Valve Corp.", true),
            new CatalogGame("Epic Games и Fortnite", "EpicGamesLauncher.exe; FortniteClient-Win64-Shipping.exe; FortniteLauncher.exe", "Epic Games Inc.", true),
            new CatalogGame("Roblox", "RobloxPlayerBeta.exe; RobloxPlayerLauncher.exe; RobloxStudioBeta.exe", "Roblox Corporation", true),
            new CatalogGame("Minecraft", "Minecraft.exe; MinecraftLauncher.exe; Minecraft.Windows.exe; TLauncher.exe", null, false),
            new CatalogGame("Rust", "RustClient.exe; Rust.exe", null, false),
            new CatalogGame("Battle.net и игры Blizzard", "Battle.net.exe; Battle.net Launcher.exe; Overwatch.exe; Wow.exe; Diablo IV.exe; Hearthstone.exe", "Blizzard Entertainment, Inc.", true),
            new CatalogGame("League of Legends / Valorant (Riot)", "RiotClientServices.exe; RiotClientUx.exe; LeagueClient.exe; League of Legends.exe; VALORANT.exe; VALORANT-Win64-Shipping.exe", "Riot Games, Inc.", true),
            new CatalogGame("EA app и игры EA", "EADesktop.exe; EALauncher.exe; Origin.exe", "Electronic Arts, Inc.", true),
            new CatalogGame("Ubisoft Connect", "UbisoftConnect.exe; upc.exe", null, false),
            new CatalogGame("Мир танков / World of Tanks", "WorldOfTanks.exe; wgc.exe; lgc.exe; WorldOfWarships.exe", null, false),
            new CatalogGame("GTA V", "GTA5.exe; PlayGTAV.exe; GTA5_Enhanced.exe", null, false),
            new CatalogGame("PUBG", "TslGame.exe", null, false),
            new CatalogGame("Apex Legends", "r5apex.exe; r5apex_dx12.exe", null, false),
            new CatalogGame("Genshin Impact", "GenshinImpact.exe; YuanShen.exe", null, false),
            new CatalogGame("Among Us", "Among Us.exe", null, false),
            new CatalogGame("Terraria", "Terraria.exe", null, false),
            new CatalogGame("Fall Guys", "FallGuys_client_game.exe; FallGuys_client.exe", null, false),
            new CatalogGame("Geometry Dash", "GeometryDash.exe", null, false),
            new CatalogGame("osu!", "osu!.exe", null, false),
            new CatalogGame("Warframe", "Warframe.x64.exe", null, false),
            new CatalogGame("Dead by Daylight", "DeadByDaylight-Win64-Shipping.exe", null, false),
            new CatalogGame("Rocket League", "RocketLeague.exe", null, false),
            new CatalogGame("Brawlhalla", "Brawlhalla.exe", null, false),
            new CatalogGame("Stumble Guys", "Stumble Guys.exe", null, false),
            new CatalogGame("Valheim", "valheim.exe", null, false),
        };

        /// <summary>Встроенная база игровых сайтов (собранная по категориям для блокировки одной кнопкой).</summary>
        public static readonly SiteCategory[] SiteCategories =
        {
            new SiteCategory("browser_flash", "Браузерные и флеш-игры (HTML5 / Flash)",
                "Популярные порталы бесплатных игр прямо в браузере (Poki, CrazyGames, Y8, Яндекс Игры, Igroutka и др.)",
                new[]
                {
                    "poki.com", "poki.ru", "crazygames.com", "crazygames.ru", "y8.com", "miniclip.com", "friv.com",
                    "kongregate.com", "armorgames.com", "newgrounds.com", "agame.com", "kizi.com", "lagged.com",
                    "coolmathgames.com", "silvergames.com", "1001games.com", "gamedistribution.com", "itch.io",
                    "playhop.com", "igroutka.ru", "games.yandex.ru", "games.yandex.com", "games.mail.ru",
                    "vsegames.ru", "vseigru.net", "game-game.com.ua", "flashgames.ru", "igry-online.net",
                    "multoigri.ru", "igri-2012.ru", "onlineguru.ru", "addictinggames.com", "hoodamath.com",
                    "mathplayground.com", "gameflare.com", "kbhgames.com", "twoplayergames.org", "play-games.com",
                    "gamesgames.com", "girlsgogames.com", "pogo.com", "arkadium.com", "zone.msn.com", "bgames.com",
                    "freeonlinegames.com", "fog.com", "notdoppler.com", "ninjakiwi.com", "nitrome.com",
                    "miniplay.com", "gogy.com", "yad.com", "yiv.com", "kiz10.com", "gamaverse.com", "snokido.com",
                    "plays.org", "gamemonetize.com", "gamepix.com", "html5games.com", "softgames.com",
                    "spilgames.com", "yepi.com", "friv4school.com", "unblockedgames.gg", "unblockedgames66.com",
                    "unblockedgames76.com", "unblocked-games.s3.amazonaws.com", "classroom6x.gitlab.io"
                }, "Browser & Flash Games (HTML5 / Flash)", "Браузерні та флеш-ігри (HTML5 / Flash)"),

            new SiteCategory("io_games", "Онлайн .io игры",
                "Многопользовательские браузерные игры (Agar.io, Slither.io, Krunker, Bloxd, 1v1.lol и др.)",
                new[]
                {
                    "io-games.io", "iogames.space", "iogames.onl", "agar.io", "slither.io", "diep.io",
                    "krunker.io", "shellshock.io", "bloxd.io", "smashkarts.io", "skribbl.io", "gartic.io",
                    "garticphone.com", "paperio.site", "paper-io.com", "territorial.io", "kirka.io",
                    "tetr.io", "bonk.io", "evowars.io", "wormax.io", "wormate.io", "moomoo.io",
                    "zombsroyale.io", "surviv.io", "survev.io", "1v1.lol", "justbuild.lol", "voxiom.io",
                    "venge.io", "deeeep.io", "mope.io", "starve.io", "lordz.io", "hole-io.com",
                    "sploop.io", "florr.io", "arras.io", "wings.io", "brutal.io", "littlebigsnake.com",
                    "gulper.io", "narrow.one", "deadshot.io", "repuls.io", "ev.io", "yohoho.io"
                }, "Online .io Games", "Онлайн .io ігри"),

            new SiteCategory("online_games", "Крупные онлайн-игры",
                "Официальные сайты Roblox, Minecraft, Fortnite, Valorant, Танки, Genshin Impact, Rust и др.",
                new[]
                {
                    "roblox.com", "rbxcdn.com", "minecraft.net", "mojang.com", "fortnite.com",
                    "leagueoflegends.com", "playvalorant.com", "dota2.com", "counter-strike.net",
                    "worldoftanks.ru", "worldoftanks.eu", "worldoftanks.com", "tanki.su", "tankionline.com",
                    "warthunder.ru", "warthunder.com", "genshin.hoyoverse.com", "hoyoverse.com", "mihoyo.com",
                    "honkaiimpact3.hoyoverse.com", "hsr.hoyoverse.com", "brawlstars.com", "clashroyale.com",
                    "clashofclans.com", "pubg.com", "playapex.com", "callofduty.com", "overwatch.blizzard.com",
                    "hearthstone.blizzard.com", "worldofwarcraft.blizzard.com", "rust.facepunch.com",
                    "facepunch.com", "rocketleague.com", "fallguys.com", "stumbleguys.com", "amongus.com",
                    "innersloth.com", "osu.ppy.sh", "ppy.sh", "warframe.com", "pathofexile.com",
                    "escapefromtarkov.com", "brawlhalla.com", "deadbydaylight.com", "valheimgame.com",
                    "tlauncher.org", "tlauncher.ru"
                }, "Major Online Games", "Великі онлайн-ігри"),

            new SiteCategory("stores", "Магазины игр, лаунчеры и моды",
                "Steam, Epic Games Store, VK Play, Battle.net, EA, GOG, сайты модов (CurseForge, NexusMods)",
                new[]
                {
                    "steampowered.com", "store.steampowered.com", "steamcommunity.com", "steamstatic.com",
                    "epicgames.com", "store.epicgames.com", "gog.com", "vkplay.ru", "my.games", "lesta.ru",
                    "battle.net", "ea.com", "origin.com", "ubisoft.com", "ubisoftconnect.com",
                    "rockstargames.com", "socialclub.rockstargames.com", "humblebundle.com", "fanatical.com",
                    "greenmangaming.com", "g2a.com", "kinguin.net", "instant-gaming.com", "eneba.com",
                    "plati.market", "gamejolt.com", "nexusmods.com", "curseforge.com", "modrinth.com",
                    "kanobu.ru", "stopgame.ru", "igromania.ru", "playground.ru"
                }, "Game Stores, Launchers & Mods", "Магазини ігор, лаунчери та моди"),

            new SiteCategory("publishers", "Разработчики и издатели игр",
                "Valve, Riot Games, Blizzard, Activision, Supercell, Nintendo, PlayStation, Xbox, Bethesda и др.",
                new[]
                {
                    "valvesoftware.com", "riotgames.com", "blizzard.com", "activision.com", "supercell.com",
                    "wargaming.net", "gaijin.net", "nintendo.com", "nintendo.ru", "playstation.com",
                    "xbox.com", "bethesda.net", "cdprojektred.com", "capcom.com", "sega.com",
                    "square-enix.com", "bandainamcoent.com", "konami.com", "2k.com", "take2games.com",
                    "paradoxinteractive.com", "devolverdigital.com", "relogic.com", "terraria.org",
                    "klei.com", "bungie.net", "respawn.com", "crytek.com", "focus-entmt.com",
                    "thqnordic.com", "fromsoftware.jp", "larian.com", "team17.com", "ubisoft.ru",
                    "dev.epicgames.com"
                }, "Game Developers & Publishers", "Розробники та видавці ігор"),

            new SiteCategory("cloud_stream", "Облачный гейминг и игровые стримы",
                "Запуск игр в облаке без установки (GeForce NOW, now.gg, Boosteroid, VK Play Cloud) и Twitch",
                new[]
                {
                    "now.gg", "play.geforcenow.com", "geforcenow.com", "boosteroid.com", "shadow.tech",
                    "cloudbase.gg", "luna.amazon.com", "cloud.vkplay.ru", "mtsfogplay.ru", "fogplay.mts.ru",
                    "gfn.ru", "gfn.am", "twitch.tv", "kick.com", "trovo.live"
                }, "Cloud Gaming & Streaming", "Хмарний геймінг та стріми"),
        };

        public static readonly string[] Sites = SiteCategories.SelectMany(c => c.Domains).Distinct().ToArray();

        public static int TotalPackDomains()
        {
            return Sites.Length;
        }

        public static IEnumerable<string> ActivePackDomains(Config cfg)
        {
            if (cfg == null) yield break;
            var disabled = new HashSet<string>(cfg.DisabledSiteCategories ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (SiteCategory cat in SiteCategories)
            {
                if (disabled.Contains(cat.Id)) continue;
                foreach (string d in cat.Domains) yield return d;
            }
        }
    }
}
