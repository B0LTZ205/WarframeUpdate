using System.Configuration;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using WarframeTracker.Models;

namespace WarframeTracker.Services
{
    public class WarframeService
    {
        private static readonly HttpClient _client;
        private const string DefaultBaseUrl = "https://api.warframestat.us/";

        // After a failed request, wait this long before asking the API again. Without it,
        // every page view during an outage would wait for ten requests to time out.
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

        // Simple in-memory cache: key -> (data, expiry, stale). Stale means the last request failed,
        // so Data is the last good response, or null if there has never been one.
        private static readonly Dictionary<string, (object Data, DateTime Expiry, bool Stale)> _cache
            = new Dictionary<string, (object, DateTime, bool)>();

        static WarframeService()
        {
            _client = new HttpClient();
            var baseUrl = ConfigurationManager.AppSettings["WarframeApiBaseUrl"];
            _client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl);
            _client.DefaultRequestHeaders.Add("Accept", "application/json");
            _client.Timeout = TimeSpan.FromSeconds(8);
        }

        // ── Incarnon Genesis Rotation ──────────────────────────
        // The API publishes the live rotation (Steel Path Circuit rewards). The table below supplies
        // weapon types, and a best-guess rotation for when the API is unavailable.
        // Resets every Monday 00:00 UTC. Cycles through sets in order.
        // Reference: Monday 2024-01-08 00:00 UTC = Set 1.
        private static readonly DateTime IncarnOnReferenceDate =
            new DateTime(2024, 1, 8, 0, 0, 0, DateTimeKind.Utc);

        private static readonly List<List<IncarnOnWeapon>> IncarnOnSets =
            new List<List<IncarnOnWeapon>>
        {
            new List<IncarnOnWeapon> // Week 1 (A)
            {
                new IncarnOnWeapon { Name = "Braton", Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Lato",   Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Skana",  Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Paris",  Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Kunai",  Type = WeaponType.Secondary },
            },
            new List<IncarnOnWeapon> // Week 2 (B)
            {
                new IncarnOnWeapon { Name = "Boar",     Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Gammacor", Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Angstrum", Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Gorgon",   Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Anku",     Type = WeaponType.Melee     },
            },
            new List<IncarnOnWeapon> // Week 3 (C)
            {
                new IncarnOnWeapon { Name = "Bo",     Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Latron", Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Furis",  Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Furax",  Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Strun",  Type = WeaponType.Primary   },
            },
            new List<IncarnOnWeapon> // Week 4 (D)
            {
                new IncarnOnWeapon { Name = "Lex",            Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Magistar",       Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Boltor",         Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Bronco",         Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Ceramic Dagger", Type = WeaponType.Melee     },
            },
            new List<IncarnOnWeapon> // Week 5 (E)
            {
                new IncarnOnWeapon { Name = "Torid",         Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Dual Toxocyst", Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Dual Ichor",    Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Miter",         Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Atomos",        Type = WeaponType.Secondary },
            },
            new List<IncarnOnWeapon> // Week 6 (F)
            {
                new IncarnOnWeapon { Name = "Ack & Brunt", Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Soma",        Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Vasto",       Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Nami Solo",   Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Burston",     Type = WeaponType.Primary   },
            },
            new List<IncarnOnWeapon> // Week 7 (G)
            {
                new IncarnOnWeapon { Name = "Zylok",  Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Sibear",  Type = WeaponType.Melee     },
                new IncarnOnWeapon { Name = "Dread",   Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Despair", Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Hate",    Type = WeaponType.Melee     },
            },
            new List<IncarnOnWeapon> // Week 8 (H)
            {
                new IncarnOnWeapon { Name = "Dera",    Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Sybaris", Type = WeaponType.Primary   },
                new IncarnOnWeapon { Name = "Cestra",  Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Sicarus", Type = WeaponType.Secondary },
                new IncarnOnWeapon { Name = "Okina",   Type = WeaponType.Melee     },
            },
        };

        public static IncarnOnWeekModel GetCurrentIncarnOn(DuviriCycleModel duviri, DateTime now)
        {
            var live = duviri?.Choices?
                .FirstOrDefault(c => string.Equals(c.Category, "hard", StringComparison.OrdinalIgnoreCase))?
                .Choices;

            List<IncarnOnWeapon> weapons;
            if (live != null && live.Count > 0)
            {
                weapons = live.Select(ToIncarnOnWeapon).ToList();
            }
            else
            {
                var weeksSinceRef = (int)Math.Floor((now - IncarnOnReferenceDate).TotalDays / 7.0);
                var setIndex = ((weeksSinceRef % IncarnOnSets.Count) + IncarnOnSets.Count) % IncarnOnSets.Count;
                weapons = IncarnOnSets[setIndex];
            }

            // Next Monday 00:00 UTC
            var daysUntilMonday = ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7;
            if (daysUntilMonday == 0) daysUntilMonday = 7;

            return new IncarnOnWeekModel
            {
                Weapons = weapons,
                NextReset = now.Date.AddDays(daysUntilMonday),
            };
        }

        // The API may send names as "DualToxocyst" or "AckAndBrunt"; match them to the table's spelling.
        private static IncarnOnWeapon ToIncarnOnWeapon(string apiName)
        {
            var known = IncarnOnSets.SelectMany(s => s)
                .FirstOrDefault(w => NormalizeWeaponName(w.Name) == NormalizeWeaponName(apiName));

            return known ?? new IncarnOnWeapon
            {
                Name = Regex.Replace(apiName ?? "", "(?<=[a-z])(?=[A-Z])", " ")
            };
        }

        private static string NormalizeWeaponName(string name)
        {
            return Regex.Replace((name ?? "").Replace("And", ""), "[^A-Za-z]", "").ToLowerInvariant();
        }

        public async Task<DashboardViewModel> GetDashboardAsync()
        {
            var sortieTask       = FetchAsync<SortieModel>("pc/sortie", TimeSpan.FromMinutes(10));
            var nightwaveTask    = FetchAsync<NightwaveModel>("pc/nightwave", TimeSpan.FromMinutes(10));
            var fissuresTask     = FetchAsync<List<FissureModel>>("pc/fissures", TimeSpan.FromSeconds(30));
            var voidTraderTask   = FetchAsync<VoidTraderModel>("pc/voidTrader", TimeSpan.FromMinutes(30));
            var dailyDealsTask   = FetchAsync<List<DailyDealModel>>("pc/dailyDeals", TimeSpan.FromMinutes(10));
            var invasionsTask    = FetchAsync<List<InvasionModel>>("pc/invasions", TimeSpan.FromMinutes(5));
            var cetusCycleTask   = FetchAsync<CetusCycleModel>("pc/cetusCycle", TimeSpan.FromMinutes(2));
            var vallisCycleTask  = FetchAsync<VallisCycleModel>("pc/vallisCycle", TimeSpan.FromMinutes(2));
            var arbitrationTask  = FetchAsync<ArbitrationModel>("pc/arbitration", TimeSpan.FromMinutes(1));
            var archonHuntTask   = FetchAsync<ArchonHuntModel>("pc/archonHunt", TimeSpan.FromMinutes(30));
            var duviriTask       = FetchAsync<DuviriCycleModel>("pc/duviriCycle", TimeSpan.FromMinutes(10));

            await Task.WhenAll(sortieTask, nightwaveTask, fissuresTask, voidTraderTask,
                               dailyDealsTask, invasionsTask, cetusCycleTask, vallisCycleTask,
                               arbitrationTask, archonHuntTask, duviriTask);

            var (sortie, sortieStale)           = await sortieTask;
            var (nightwave, nightwaveStale)     = await nightwaveTask;
            var (fissuresRaw, fissuresStale)    = await fissuresTask;
            var (voidTrader, traderStale)       = await voidTraderTask;
            var (dailyDeals, dealsStale)        = await dailyDealsTask;
            var (invasions, invasionsStale)     = await invasionsTask;
            var (cetusCycle, cetusStale)        = await cetusCycleTask;
            var (vallisCycle, vallisStale)      = await vallisCycleTask;
            var (arbitration, arbitrationStale) = await arbitrationTask;
            var (archonHunt, archonHuntStale)   = await archonHuntTask;
            var (duviri, _)                     = await duviriTask;

            var fissures = (fissuresRaw ?? new List<FissureModel>())
                .Where(f => f.Expiry > DateTime.UtcNow && !f.IsStorm)
                .OrderBy(f => f.Expiry)
                .ToList();

            // Discard only if BOTH node AND type look like transitional placeholder data.
            bool badNode = string.IsNullOrWhiteSpace(arbitration?.Node) ||
                           string.Equals(arbitration?.Node, "SolNode000", StringComparison.OrdinalIgnoreCase);
            bool badType = string.IsNullOrWhiteSpace(arbitration?.Type) ||
                           string.Equals(arbitration?.Type, "Unknown", StringComparison.OrdinalIgnoreCase);

            if (arbitration != null && badNode && badType)
            {
                lock (_cache) { _cache.Remove("pc/arbitration"); }
                arbitration = null;
            }

            bool apiOffline = sortieStale || nightwaveStale || fissuresStale || traderStale
                           || dealsStale  || invasionsStale || cetusStale    || vallisStale
                           || archonHuntStale;

            return new DashboardViewModel
            {
                Sortie = sortie,
                Nightwave = nightwave,
                Fissures = fissures,
                VoidTrader = voidTrader,
                DailyDeals = dailyDeals ?? new List<DailyDealModel>(),
                Invasions = invasions ?? new List<InvasionModel>(),
                CetusCycle = cetusCycle,
                VallisCycle = vallisCycle,
                ApiOffline = apiOffline,
                IncarnOn      = GetCurrentIncarnOn(duviri, DateTime.UtcNow),
                Arbitration   = arbitration,
                ArchonHunt    = archonHunt,
            };
        }


        private static async Task<(T Data, bool WasStale)> FetchAsync<T>(string endpoint, TimeSpan cacheDuration) where T : class
        {
            T stale = null;
            lock (_cache)
            {
                if (_cache.TryGetValue(endpoint, out var cached))
                {
                    stale = (T)cached.Data;
                    if (cached.Expiry > DateTime.UtcNow)
                    {
                        return (stale, cached.Stale);
                    }
                }
            }

            try
            {
                using (var response = await _client.GetAsync($"{endpoint}?language=en"))
                {
                    response.EnsureSuccessStatusCode();

                    var data = JsonConvert.DeserializeObject<T>(await response.Content.ReadAsStringAsync());
                    if (data != null)
                    {
                        lock (_cache)
                        {
                            _cache[endpoint] = (data, DateTime.UtcNow.Add(cacheDuration), false);
                        }
                        return (data, false);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning($"[WarframeService] {endpoint} failed: {ex.Message}");
            }

            lock (_cache)
            {
                _cache[endpoint] = (stale, DateTime.UtcNow.Add(RetryDelay), true);
            }
            return (stale, true);
        }
    }
}
