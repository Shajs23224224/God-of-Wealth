using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Microsoft.Data.Sqlite;
using Terraria;
using TerrariaApi.Server;
using TShockAPI;
using TShockAPI.Hooks;

namespace GodOfWealthPlugin
{
    public class Nivel
    {
        public string Nombre;
        public long Minimo;        // en monedas de cobre
        public int BonusMonedas;   // % extra sobre el valor del enemigo
        public int[] Buffs;
        public Nivel() { }
        public Nivel(string n, long min, int bonus, params int[] buffs)
        { Nombre = n; Minimo = min; BonusMonedas = bonus; Buffs = buffs; }
    }

    public class Ajustes
    {
        public string Permiso = "Godofwealth";
        public bool NivelesPorPermiso = false;   // exige Godofwealth.oro, etc.
        public bool ContarBancos = true;
        public long AlertaAuditoria = 50_000_000;
        public double InteresPorHora = 5;
        public long MetaDonaciones = 5_000_000;
        // 11 Shine, 5 Ironskin, 3 Swiftness, 2 Regeneration, 104 Mining, 114 Endurance,
        // 113 Lifeforce, 117 Wrath, 115 Rage, 111 Dangersense, 9 Spelunker, 105 Heartreach
        public List<Nivel> Niveles = new()
        {
            new Nivel("Bronce",        10_000,  5, 11),
            new Nivel("Plata",        100_000, 10, 11, 5, 3),
            new Nivel("Oro",        1_000_000, 15, 11, 5, 3, 2, 104),
            new Nivel("Platino",   10_000_000, 25, 11, 5, 3, 2, 104, 114, 113, 117),
            new Nivel("Diamante", 100_000_000, 40, 11, 5, 3, 2, 104, 114, 113, 117, 115, 111, 9, 105)
        };
        public Dictionary<string, long> Costos = new()
        {
            ["comida"] = 20_000, ["vida"] = 50_000, ["subasta"] = 100_000,
            ["lluvia"] = 50_000, ["midas"] = 100_000, ["impuesto"] = 200_000,
            ["golem"] = 500_000, ["decreto"] = 1_000_000, ["invasion"] = 5_000_000
        };
        public Dictionary<string, int> EnfriamientoSegundos = new()
        {
            ["comida"] = 10, ["vida"] = 30, ["subasta"] = 30, ["lluvia"] = 30, ["midas"] = 120,
            ["impuesto"] = 120, ["golem"] = 60, ["decreto"] = 600, ["invasion"] = 1800
        };
        public int[] BuffsSubasta = { 5, 2, 3, 117, 115, 114, 113, 104, 9, 111, 257 };
    }

    public class Deuda { public string Prestamista, Deudor; public long Capital; public DateTime Desde; }
    public class Duelo { public string A, B; public long Apuesta; }
    public class Tesoro { public int X, Y; public long Cantidad; }
    public class Datos
    {
        public Dictionary<string, long> Pendientes = new();
        public Dictionary<string, long> Recompensas = new();
        public List<Deuda> Deudas = new();
        public List<Duelo> Duelos = new();
        public List<Tesoro> Tesoros = new();
        public long Donado;
    }

    [ApiVersion(2, 1)]
    public class GodOfWealth : TerrariaPlugin
    {
        public override string Name => "GodOfWealth";
        public override string Author => "Yamasha";
        public override string Description => "Entre más monedas, más poder.";
        public override Version Version => new Version(1, 0, 0);

        static readonly (int Id, long Valor)[] Monedas =
            { (74, 1_000_000), (73, 10_000), (72, 100), (71, 1) };

        Ajustes cfg = new();
        Datos datos = new();
        Command comando;
        Command comandoGow;
        Dictionary<string, long> autorizacionesGow = new();
        readonly Dictionary<int, (bool Gow, DateTime Consultado)> cacheRazasGow = new();
        DateTime ultimoErrorOrigen = DateTime.MinValue;
        int tick;
        readonly Random azar = new();
        readonly Dictionary<string, int> nivel = new();
        readonly Dictionary<string, long> ultima = new();
        readonly Dictionary<string, DateTime> espera = new();
        readonly Dictionary<string, DateTime> midas = new();
        readonly Dictionary<string, DateTime> impuesto = new();
        readonly Dictionary<string, int> usosVida = new();
        readonly Dictionary<int, (string Atacante, DateTime Cuando)> golpePvp = new();
        readonly Dictionary<string, (string Tipo, string De, long Cant, DateTime Expira)> ofertas = new();
        readonly HashSet<int> muertos = new();
        readonly List<string> auditoria = new();

        string Carpeta => Path.Combine(TShock.SavePath, "GodOfWealth");
        string RutaCfg => Path.Combine(Carpeta, "config.json");
        string RutaDatos => Path.Combine(Carpeta, "datos.json");
        string RutaAutorizaciones => Path.Combine(Carpeta, "autorizaciones.json");
        string RutaPerfilesOrigins => Path.Combine(TShock.SavePath, "Origins", "perfiles.sqlite");

        public GodOfWealth(Main game) : base(game) { Order = 1; }

        public override void Initialize()
        {
            Directory.CreateDirectory(Carpeta);
            cfg = Leer<Ajustes>(RutaCfg);
            datos = Leer<Datos>(RutaDatos);
            autorizacionesGow = Leer<Dictionary<string, long>>(RutaAutorizaciones) ?? new();
            LimpiarAutorizacionesGow();
            // Duelos cortados por un reinicio: se devuelven las apuestas
            foreach (var d in datos.Duelos.ToList()) { Abonar(d.A, d.Apuesta); Abonar(d.B, d.Apuesta); }
            datos.Duelos.Clear();
            Guardar();

            comando = new Command(Comando, "gw", "riqueza");
            comandoGow = new Command(ComandoAutorizacionGow, "gow");
            Commands.ChatCommands.Add(comando);
            Commands.ChatCommands.Add(comandoGow);
            ServerApi.Hooks.GameUpdate.Register(this, AlActualizar);
            ServerApi.Hooks.NpcKilled.Register(this, AlMatar);
            ServerApi.Hooks.ServerLeave.Register(this, AlSalir);
            GetDataHandlers.NPCStrike += AlGolpearNpc;
            GetDataHandlers.PlayerDamage += AlDanarJugador;
            GeneralHooks.ReloadEvent += AlRecargar;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Commands.ChatCommands.Remove(comando);
                Commands.ChatCommands.Remove(comandoGow);
                ServerApi.Hooks.GameUpdate.Deregister(this, AlActualizar);
                ServerApi.Hooks.NpcKilled.Deregister(this, AlMatar);
                ServerApi.Hooks.ServerLeave.Deregister(this, AlSalir);
                GetDataHandlers.NPCStrike -= AlGolpearNpc;
                GetDataHandlers.PlayerDamage -= AlDanarJugador;
                GeneralHooks.ReloadEvent -= AlRecargar;
                Guardar();
            }
            base.Dispose(disposing);
        }

        // ---------- Archivos ----------
        T Leer<T>(string ruta) where T : new()
        {
            if (!File.Exists(ruta))
            {
                var nuevo = new T();
                File.WriteAllText(ruta, JsonConvert.SerializeObject(nuevo, Formatting.Indented));
                return nuevo;
            }
            // Si el JSON está mal, el plugin avisa y no sobrescribe el archivo
            return JsonConvert.DeserializeObject<T>(File.ReadAllText(ruta),
                new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace });
        }

        void Guardar() => File.WriteAllText(RutaDatos, JsonConvert.SerializeObject(datos, Formatting.Indented));

        void AlRecargar(ReloadEventArgs e)
        {
            try { cfg = Leer<Ajustes>(RutaCfg); e.Player.SendSuccessMessage("GodOfWealth recargado."); }
            catch (Exception ex) { e.Player.SendErrorMessage("Config de GodOfWealth inválida: " + ex.Message); }
        }

        // ---------- Dinero ----------
        static long Valor(Item it)
        {
            if (it == null || it.IsAir) return 0;
            foreach (var m in Monedas) if (it.type == m.Id) return m.Valor * it.stack;
            return 0;
        }

        long Riqueza(TSPlayer p)
        {
            var t = p.TPlayer;
            long total = t.inventory.Take(54).Sum(i => Valor(i));
            if (cfg.ContarBancos)
                foreach (var banco in new[] { t.bank, t.bank2, t.bank3, t.bank4 })
                    total += banco.item.Sum(i => Valor(i));
            return total;
        }

        static string Formato(long c)
        {
            var partes = new List<string>();
            string[] nombres = { "platino", "oro", "plata", "cobre" };
            for (int i = 0; i < 4; i++)
            {
                long n = c / Monedas[i].Valor;
                c %= Monedas[i].Valor;
                if (n > 0) partes.Add($"{n} {nombres[i]}");
            }
            return partes.Count == 0 ? "0 cobre" : string.Join(" ", partes);
        }

        // 5 = 5 oro; sufijos: pt (platino), o (oro), pl (plata), c (cobre)
        static bool Cantidad(string texto, out long c)
        {
            long mult = 10_000;
            string s = texto.ToLower();
            if (s.EndsWith("pt")) { mult = 1_000_000; s = s[..^2]; }
            else if (s.EndsWith("pl")) { mult = 100; s = s[..^2]; }
            else if (s.EndsWith("o")) s = s[..^1];
            else if (s.EndsWith("c")) { mult = 1; s = s[..^1]; }
            bool ok = long.TryParse(s, out long n) && n > 0 && n <= 10_000_000;
            c = ok ? n * mult : 0;
            return ok;
        }

        bool Cobrar(TSPlayer p, long costo)
        {
            if (!Main.ServerSideCharacter) { p.SendErrorMessage("Gastar monedas requiere SSC activado."); return false; }
            var inv = p.TPlayer.inventory;
            long total = inv.Take(54).Sum(i => Valor(i));
            if (total < costo) { p.SendErrorMessage($"Necesitas {Formato(costo)} en el inventario."); return false; }

            var libres = new List<int>();
            for (int i = 0; i < 54; i++)
                if (Valor(inv[i]) > 0) { inv[i].TurnToAir(); libres.Add(i); }
            for (int i = 50; i < 54; i++)
                if (inv[i].IsAir && !libres.Contains(i)) libres.Add(i);
            var orden = libres.OrderByDescending(i => i >= 50).ToList();

            long resto = total - costo;
            int k = 0;
            foreach (var m in Monedas)
                while (resto >= m.Valor && k < orden.Count)
                {
                    int n = (int)Math.Min(resto / m.Valor, m.Id == 74 ? 9999 : 99);
                    inv[orden[k]].SetDefaults(m.Id);
                    inv[orden[k]].stack = n;
                    k++;
                    resto -= n * m.Valor;
                }
            foreach (int i in orden) p.SendData(PacketTypes.PlayerSlot, "", p.Index, i);
            if (resto > 0) Abonar(p.Account.Name, resto);
            return true;
        }

        static void DarMonedas(TSPlayer p, long c)
        {
            foreach (var m in Monedas)
                while (c >= m.Valor)
                {
                    int n = (int)Math.Min(c / m.Valor, m.Id == 74 ? 9999 : 99);
                    p.GiveItem(m.Id, n);
                    c -= n * m.Valor;
                }
        }

        // Todo pago queda guardado y se entrega cuando el jugador está conectado y vivo
        void Abonar(string cuenta, long c)
        {
            datos.Pendientes.TryGetValue(cuenta, out long antes);
            datos.Pendientes[cuenta] = antes + c;
            Guardar();
        }

        // ---------- Integración independiente con ORIGINS ----------
        // ORIGINS conserva el perfil como fuente autoritativa. GodOfWealth solo lee
        // la raza persistida y no comparte assemblies ni referencias de proyecto.
        bool TieneRazaGow(TSPlayer p, bool forzarConsulta = false)
        {
            if (p?.Account == null || p.Account.ID <= 0) return false;
            int id = p.Account.ID;
            DateTime ahora = DateTime.UtcNow;
            if (!forzarConsulta && cacheRazasGow.TryGetValue(id, out var cache) &&
                (ahora - cache.Consultado).TotalSeconds < 5)
                return cache.Gow;

            bool gow = false;
            try
            {
                if (File.Exists(RutaPerfilesOrigins))
                {
                    var cadena = new SqliteConnectionStringBuilder
                    {
                        DataSource = RutaPerfilesOrigins,
                        Mode = SqliteOpenMode.ReadOnly,
                        Pooling = false,
                        DefaultTimeout = 1
                    };
                    using var conexion = new SqliteConnection(cadena.ToString());
                    conexion.Open();
                    using var consulta = conexion.CreateCommand();
                    consulta.CommandText = "SELECT race FROM profile WHERE account_id = $accountId LIMIT 1;";
                    consulta.Parameters.AddWithValue("$accountId", id);
                    gow = string.Equals(Convert.ToString(consulta.ExecuteScalar()), "gow",
                        StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                if ((ahora - ultimoErrorOrigen).TotalSeconds >= 30)
                {
                    ultimoErrorOrigen = ahora;
                    TShock.Log.Info("[GodOfWealth] No se pudo consultar el perfil ORIGINS: " + ex.GetType().Name);
                }
            }

            cacheRazasGow[id] = (gow, ahora);
            return gow;
        }

        bool TieneAcceso(TSPlayer p) =>
            p != null && (p.HasPermission(cfg.Permiso) || (p.IsLoggedIn && TieneRazaGow(p)));

        void LimpiarAutorizacionesGow()
        {
            long ahora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool cambio = false;
            foreach (var id in autorizacionesGow.Where(x => x.Value <= ahora).Select(x => x.Key).ToArray())
                cambio |= autorizacionesGow.Remove(id);
            if (cambio) GuardarAutorizacionesGow();
        }

        void GuardarAutorizacionesGow()
        {
            string temporal = RutaAutorizaciones + ".tmp";
            File.WriteAllText(temporal, JsonConvert.SerializeObject(autorizacionesGow, Formatting.Indented));
            File.Move(temporal, RutaAutorizaciones, true);
        }

        bool PuedeAdministrarGow(TSPlayer p)
        {
            if (ReferenceEquals(p, TSPlayer.Server)) return true;
            return p != null && (
                p.HasPermission("tshock.admin") ||
                p.HasPermission(cfg.Permiso + ".admin") ||
                string.Equals(p.Group?.Name, "owner", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Account?.Group, "owner", StringComparison.OrdinalIgnoreCase));
        }

        void ComandoAutorizacionGow(CommandArgs a)
        {
            var caller = a.Player;
            var x = a.Parameters;
            if (!PuedeAdministrarGow(caller))
            {
                caller.SendErrorMessage("Solo un administrador/owner puede autorizar la raza GOW.");
                return;
            }
            if (x.Count < 2 || !string.Equals(x[0], "on", StringComparison.OrdinalIgnoreCase))
            {
                caller.SendInfoMessage("Uso: /GOW On <jugador>");
                return;
            }

            string nombre = string.Join(" ", x.Skip(1)).Trim();
            var candidatos = Conectados().Where(q => q.IsLoggedIn && q.Account != null &&
                (string.Equals(q.Name, nombre, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(q.Account.Name, nombre, StringComparison.OrdinalIgnoreCase)))
                .Distinct().Take(2).ToArray();
            if (candidatos.Length != 1)
            {
                caller.SendErrorMessage("Jugador conectado no encontrado o nombre ambiguo. Usa su nombre exacto.");
                return;
            }

            var target = candidatos[0];
            if (TieneRazaGow(target, true))
            {
                caller.SendInfoMessage($"{target.Name} ya tiene la raza GOW confirmada.");
                return;
            }

            long vence = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 60_000;
            string id = target.Account.ID.ToString(System.Globalization.CultureInfo.InvariantCulture);
            autorizacionesGow[id] = vence;
            try
            {
                GuardarAutorizacionesGow();
                caller.SendSuccessMessage($"Autorización GOW concedida a {target.Name} durante 60 segundos.");
                target.SendSuccessMessage("Se te autorizó a elegir la raza GOW.");
                target.SendInfoMessage("Ejecuta /raza elegir GOW y después /raza confirmar antes de que pasen 60 segundos.");
            }
            catch (Exception ex)
            {
                autorizacionesGow.Remove(id);
                caller.SendErrorMessage("No se pudo guardar la autorización GOW: " + ex.GetType().Name);
            }
        }

        // ---------- Utilidades ----------
        static IEnumerable<TSPlayer> Conectados() =>
            TShock.Players.Where(p => p != null && p.Active && p.TPlayer != null);

        static TSPlayer PorCuenta(string cuenta) =>
            Conectados().FirstOrDefault(p => p.IsLoggedIn && p.Account.Name == cuenta);

        int NivelDe(TSPlayer p, long r)
        {
            int n = 0;
            for (int i = 0; i < cfg.Niveles.Count; i++)
            {
                var v = cfg.Niveles[i];
                if (r >= v.Minimo && (!cfg.NivelesPorPermiso || p.HasPermission($"{cfg.Permiso}.{v.Nombre.ToLower()}")))
                    n = i + 1;
            }
            return n;
        }

        // Escala logarítmica: 1 platino = x3, 100 platino = x5
        int Potencia(TSPlayer p, int baseDano) =>
            (int)(baseDano * Math.Max(1.0, Math.Log10(Riqueza(p) + 1) - 3));

        static bool Enemigo(NPC n) =>
            n.active && n.life > 0 && !n.friendly && !n.townNPC && !n.dontTakeDamage && n.type != 488;

        static void Golpear(TSPlayer p, int id, int dano)
        {
            var npc = Main.npc[id];
            npc.PlayerInteraction(p.Index);
            TSPlayer.Server.StrikeNPC(id, dano, 4f, npc.Center.X > p.TPlayer.Center.X ? 1 : -1);
        }

        static void Proyectil(TSPlayer p, float x, float y, float vy, int tipo, int dano)
        {
            int i = Projectile.NewProjectile(Projectile.GetNoneSource(), x, y, 0f, vy, tipo, dano, 2f, p.Index);
            TSPlayer.All.SendData(PacketTypes.ProjectileNew, "", i);
        }

        // ---------- Hooks ----------
        void AlActualizar(EventArgs e)
        {
            if (++tick % 30 != 0) return;
            RevisarDuelos();
            foreach (var p in Conectados().ToList())
            {
                if (p.TPlayer.dead) { if (muertos.Add(p.Index)) Perder(p); continue; }
                muertos.Remove(p.Index);
                if (!p.IsLoggedIn) continue;
                string c = p.Account.Name;

                if (datos.Pendientes.TryGetValue(c, out long pago))
                {
                    datos.Pendientes.Remove(c);
                    Guardar();
                    DarMonedas(p, pago);
                    p.SendSuccessMessage($"Recibiste {Formato(pago)}.");
                }
                if (!TieneAcceso(p)) continue;

                long r = Riqueza(p);
                if (ultima.TryGetValue(c, out long antes) && r - antes >= cfg.AlertaAuditoria)
                {
                    string aviso = $"{DateTime.Now:g} {c}: +{Formato(r - antes)}";
                    auditoria.Add(aviso);
                    if (auditoria.Count > 50) auditoria.RemoveAt(0);
                    TShock.Log.Info("[GodOfWealth] " + aviso);
                }
                ultima[c] = r;

                int n = NivelDe(p, r);
                if (nivel.TryGetValue(c, out int previo) && n > previo)
                    TSPlayer.All.SendInfoMessage($"{p.Name} ascendió a {cfg.Niveles[n - 1].Nombre}.");
                nivel[c] = n;
                if (n > 0 && tick % 120 == 0)
                    foreach (int b in cfg.Niveles[n - 1].Buffs) p.SetBuff(b, 300, true);
            }

            for (int i = datos.Tesoros.Count - 1; i >= 0; i--)
            {
                var t = datos.Tesoros[i];
                var tile = Main.tile[t.X, t.Y];
                if (tile != null && tile.active()) continue;
                var h = Conectados().FirstOrDefault(p => p.IsLoggedIn &&
                    Math.Abs(p.TileX - t.X) <= 20 && Math.Abs(p.TileY - t.Y) <= 20);
                if (h == null) continue;
                datos.Tesoros.RemoveAt(i);
                Abonar(h.Account.Name, t.Cantidad);
                TSPlayer.All.SendInfoMessage($"{h.Name} desenterró un tesoro de {Formato(t.Cantidad)}.");
            }
        }

        // Muerte: se resuelven duelos y recompensas
        void Perder(TSPlayer p)
        {
            if (!p.IsLoggedIn) return;
            string c = p.Account.Name;
            usosVida.Remove(c);
            var d = datos.Duelos.FirstOrDefault(x => x.A == c || x.B == c);
            if (d != null)
            {
                string gana = d.A == c ? d.B : d.A;
                datos.Duelos.Remove(d);
                Abonar(gana, d.Apuesta * 2);
                TSPlayer.All.SendInfoMessage($"{gana} ganó el duelo y {Formato(d.Apuesta * 2)}.");
            }
            if (golpePvp.TryGetValue(p.Index, out var g) && (DateTime.UtcNow - g.Cuando).TotalSeconds < 10
                && g.Atacante != c && datos.Recompensas.TryGetValue(c, out long premio))
            {
                datos.Recompensas.Remove(c);
                Abonar(g.Atacante, premio);
                TSPlayer.All.SendInfoMessage($"{g.Atacante} cobró la recompensa por {p.Name}: {Formato(premio)}.");
            }
            golpePvp.Remove(p.Index);
        }

        void AlSalir(LeaveEventArgs e)
        {
            golpePvp.Remove(e.Who);
            muertos.Remove(e.Who);
        }

        // Si alguien abandona un duelo, gana el que sigue conectado
        void RevisarDuelos()
        {
            foreach (var d in datos.Duelos.ToList())
            {
                bool a = PorCuenta(d.A) != null, b = PorCuenta(d.B) != null;
                if (a && b) continue;
                datos.Duelos.Remove(d);
                if (a) Abonar(d.A, d.Apuesta * 2);
                else if (b) Abonar(d.B, d.Apuesta * 2);
                else { Abonar(d.A, d.Apuesta); Abonar(d.B, d.Apuesta); }
                TSPlayer.All.SendInfoMessage("Duelo terminado por desconexión.");
            }
        }

        void AlDanarJugador(object s, GetDataHandlers.PlayerDamageEventArgs e)
        {
            var p = e.Player;
            int objetivo = e.ID;
            if (e.PVP && p != null && p.IsLoggedIn && objetivo != p.Index)
                golpePvp[objetivo] = (p.Account.Name, DateTime.UtcNow);
        }

        void AlGolpearNpc(object s, GetDataHandlers.NPCStrikeEventArgs e)
        {
            var p = e.Player;
            int id = e.ID;
            if (p == null || !p.IsLoggedIn || id < 0 || id >= Main.maxNPCs || !Enemigo(Main.npc[id])) return;
            string c = p.Account.Name;
            if (midas.TryGetValue(c, out var hasta) && DateTime.UtcNow < hasta)
            {
                midas.Remove(c);
                Main.npc[id].AddBuff(72, 1200);   // Midas
                Golpear(p, id, Potencia(p, 100));
            }
            if (impuesto.TryGetValue(c, out var fin) && DateTime.UtcNow < fin)
            {
                string k = c + "|cura";
                if (!espera.TryGetValue(k, out var t) || DateTime.UtcNow >= t)
                {
                    espera[k] = DateTime.UtcNow.AddSeconds(0.5);
                    p.Heal(4);
                }
            }
        }

        void AlMatar(NpcKilledEventArgs e)
        {
            var npc = e.npc;
            int k = npc.lastInteraction;
            if (k < 0 || k >= 255 || npc.SpawnedFromStatue || npc.value <= 0) return;
            var p = TShock.Players[k];
            if (p == null || !p.IsLoggedIn || !TieneAcceso(p)) return;
            int n = NivelDe(p, Riqueza(p));
            if (n == 0) return;
            long extra = (long)(npc.value * cfg.Niveles[n - 1].BonusMonedas / 100f);
            if (extra > 0) DarMonedas(p, extra);
        }

        // ---------- Poderes ----------
        bool Usar(TSPlayer p, string poder, int nivelMin, int multiplicador = 1)
        {
            if (NivelDe(p, Riqueza(p)) < nivelMin)
            {
                p.SendErrorMessage($"Necesitas nivel {cfg.Niveles[nivelMin - 1].Nombre}.");
                return false;
            }
            string k = p.Account.Name + "|" + poder;
            if (espera.TryGetValue(k, out var t) && DateTime.UtcNow < t)
            {
                p.SendErrorMessage($"Espera {(int)(t - DateTime.UtcNow).TotalSeconds + 1} s.");
                return false;
            }
            if (!Cobrar(p, cfg.Costos[poder] * multiplicador)) return false;
            espera[k] = DateTime.UtcNow.AddSeconds(cfg.EnfriamientoSegundos[poder]);
            return true;
        }

        void Decreto(TSPlayer p, string tipo)
        {
            int inv = tipo switch { "goblins" => 1, "escarcha" => 2, "piratas" => 3, "marcianos" => 4, _ => 0 };
            if (inv == 0 && !new[] { "dia", "noche", "lluvia", "despejar", "meteorito" }.Contains(tipo))
            {
                p.SendErrorMessage("/gw decreto dia|noche|lluvia|despejar|meteorito|goblins|escarcha|piratas|marcianos");
                return;
            }
            if (inv != 0 && Main.invasionType != 0) { p.SendErrorMessage("Ya hay una invasión."); return; }
            if (!Usar(p, inv != 0 ? "invasion" : "decreto", 4)) return;

            if (inv != 0) { Main.invasionDelay = 0; Main.StartInvasion(inv); }
            else if (tipo == "dia") TSPlayer.Server.SetTime(true, 0);
            else if (tipo == "noche") TSPlayer.Server.SetTime(false, 0);
            else if (tipo == "lluvia") Main.StartRain();
            else if (tipo == "despejar") Main.StopRain();
            else WorldGen.dropMeteor();
            TSPlayer.All.SendData(PacketTypes.WorldInfo);
            TSPlayer.All.SendInfoMessage($"Decreto de {p.Name}: {tipo}.");
        }

        TSPlayer Objetivo(TSPlayer p, string nombre)
        {
            var lista = TSPlayer.FindByNameOrID(nombre);
            if (lista.Count == 1 && lista[0].IsLoggedIn && lista[0].Index != p.Index
                && lista[0].Account.Name != p.Account.Name) return lista[0];
            p.SendErrorMessage("Jugador no válido (debe ser otro, único y con sesión iniciada).");
            return null;
        }

        void Aceptar(TSPlayer p)
        {
            string yo = p.Account.Name;
            if (!ofertas.TryGetValue(yo, out var o) || DateTime.UtcNow > o.Expira)
            { p.SendErrorMessage("No tienes ofertas vigentes."); return; }
            ofertas.Remove(yo);
            var otro = PorCuenta(o.De);
            if (otro == null) { p.SendErrorMessage("El otro jugador se desconectó."); return; }

            if (o.Tipo == "prestar")
            {
                if (!Cobrar(otro, o.Cant)) return;
                datos.Deudas.Add(new Deuda { Prestamista = o.De, Deudor = yo, Capital = o.Cant, Desde = DateTime.UtcNow });
                Abonar(yo, o.Cant);
                otro.SendSuccessMessage($"{p.Name} aceptó tu préstamo.");
                return;
            }
            if (datos.Duelos.Any(d => d.A == yo || d.B == yo || d.A == o.De || d.B == o.De))
            { p.SendErrorMessage("Uno de los dos ya está en un duelo."); return; }
            if (p.TPlayer.dead || otro.TPlayer.dead) { p.SendErrorMessage("Ambos deben estar vivos."); return; }
            if (!Cobrar(otro, o.Cant)) return;
            if (!Cobrar(p, o.Cant)) { Abonar(o.De, o.Cant); return; }
            datos.Duelos.Add(new Duelo { A = o.De, B = yo, Apuesta = o.Cant });
            Guardar();
            TSPlayer.All.SendInfoMessage($"Duelo {otro.Name} vs {p.Name} por {Formato(o.Cant * 2)}. Activen PvP: el primero en morir pierde.");
        }

        long Debe(Deuda d) =>
            (long)Math.Ceiling(d.Capital * (1 + cfg.InteresPorHora / 100 * (DateTime.UtcNow - d.Desde).TotalHours));

        void Pagar(TSPlayer p, string cuenta, long c)
        {
            var d = datos.Deudas.FirstOrDefault(x => x.Deudor == p.Account.Name &&
                x.Prestamista.Equals(cuenta, StringComparison.OrdinalIgnoreCase));
            if (d == null) { p.SendErrorMessage("No le debes nada a esa cuenta."); return; }
            long total = Debe(d);
            c = Math.Min(c, total);
            if (!Cobrar(p, c)) return;
            d.Capital = total - c;
            d.Desde = DateTime.UtcNow;
            if (d.Capital <= 0) datos.Deudas.Remove(d);
            Abonar(d.Prestamista, c);
            p.SendSuccessMessage($"Pagaste {Formato(c)}. Resta {Formato(total - c)}.");
        }

        void Comando(CommandArgs a)
        {
            var p = a.Player;
            var x = a.Parameters;
            string sub = x.Count > 0 ? x[0].ToLower() : "info";

            if (sub == "auditoria")
            {
                if (!p.HasPermission(cfg.Permiso + ".admin")) { p.SendErrorMessage("Sin permiso."); return; }
                if (auditoria.Count == 0) p.SendInfoMessage("Sin alertas.");
                foreach (var l in auditoria.TakeLast(10)) p.SendInfoMessage(l);
                return;
            }
            if (!p.RealPlayer || !p.IsLoggedIn) { p.SendErrorMessage("Inicia sesión dentro del juego."); return; }

            // Disponibles sin el permiso
            if (sub == "aceptar") { Aceptar(p); return; }
            if (sub == "deudas")
            {
                var mias = datos.Deudas.Where(d => d.Deudor == p.Account.Name || d.Prestamista == p.Account.Name).ToList();
                if (mias.Count == 0) p.SendInfoMessage("Sin deudas.");
                foreach (var d in mias) p.SendInfoMessage($"{d.Deudor} debe {Formato(Debe(d))} a {d.Prestamista}");
                return;
            }
            if (sub == "pagar")
            {
                if (x.Count == 3 && Cantidad(x[2], out long abono)) Pagar(p, x[1], abono);
                else p.SendErrorMessage("/gw pagar <cuenta> <cantidad>");
                return;
            }
            if (!TieneAcceso(p)) { p.SendErrorMessage($"Necesitas el permiso {cfg.Permiso} o haber confirmado la raza GOW."); return; }

            switch (sub)
            {
                case "info":
                    long r = Riqueza(p);
                    int n = NivelDe(p, r);
                    p.SendInfoMessage($"Riqueza: {Formato(r)} | Nivel: {(n == 0 ? "ninguno" : cfg.Niveles[n - 1].Nombre)}");
                    p.SendInfoMessage("Usa /gw ayuda para ver los poderes.");
                    break;
                case "top":
                    int puesto = 1;
                    foreach (var j in Conectados().Where(q => q.IsLoggedIn && TieneAcceso(q))
                                 .OrderByDescending(Riqueza).Take(5))
                        p.SendInfoMessage($"{puesto++}. {j.Name}: {Formato(Riqueza(j))}");
                    break;
                case "comida":
                    if (Usar(p, "comida", 1)) p.SetBuff(206, 36000, true);
                    break;
                case "vida":
                    usosVida.TryGetValue(p.Account.Name, out int usos);
                    if (Usar(p, "vida", 1, 1 << Math.Min(usos, 10)))
                    {
                        usosVida[p.Account.Name] = usos + 1;
                        p.SetBuff(113, 18000, true);
                        p.Heal(100);
                    }
                    break;
                case "subasta":
                    if (Usar(p, "subasta", 2))
                        p.SetBuff(cfg.BuffsSubasta[azar.Next(cfg.BuffsSubasta.Length)], 18000, true);
                    break;
                case "lluvia":
                    if (!Usar(p, "lluvia", 1)) break;
                    int dano = Potencia(p, 40);
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        var npc = Main.npc[i];
                        if (Enemigo(npc) && Math.Abs(npc.Center.X - p.X) < 800 && Math.Abs(npc.Center.Y - p.Y) < 600)
                            Golpear(p, i, dano);
                    }
                    for (int i = -6; i <= 6; i++)   // 158-161: monedas del Coin Gun
                        Proyectil(p, p.X + i * 40, p.Y - 320, 8f, 158 + azar.Next(4), 0);
                    break;
                case "midas":
                    if (Usar(p, "midas", 3))
                    {
                        midas[p.Account.Name] = DateTime.UtcNow.AddSeconds(60);
                        p.SendSuccessMessage("Tu próximo golpe lleva la Mano de Midas (60 s).");
                    }
                    break;
                case "impuesto":
                    if (!Usar(p, "impuesto", 4)) break;
                    impuesto[p.Account.Name] = DateTime.UtcNow.AddSeconds(30);
                    foreach (var j in Conectados())
                        if (j.Index != p.Index && j.TPlayer.hostile && p.TPlayer.hostile
                            && (p.TPlayer.team == 0 || j.TPlayer.team != p.TPlayer.team)
                            && Math.Abs(j.X - p.X) < 640 && Math.Abs(j.Y - p.Y) < 480)
                            j.SetBuff(32, 1800, true);   // Slow
                    p.SendSuccessMessage("Impuesto activo: te curas al golpear enemigos (30 s).");
                    break;
                case "golem":
                    if (!Usar(p, "golem", 3)) break;
                    // Diamante: Terraprisma (946/322). Si no: Baby Slime (266/64)
                    bool top = NivelDe(p, Riqueza(p)) >= 5;
                    p.SetBuff(top ? 322 : 64, 36000, true);
                    Proyectil(p, p.X, p.Y - 48, 0f, top ? 946 : 266, Potencia(p, 15));
                    break;
                case "decreto":
                    Decreto(p, x.Count > 1 ? x[1].ToLower() : "");
                    break;
                case "tesoro":
                    if (x.Count != 2 || !Cantidad(x[1], out long oculto)) { p.SendErrorMessage("/gw tesoro <cantidad>"); break; }
                    int tx = p.TileX, ty = p.TileY + 3;
                    if (tx < 1 || ty < 1 || tx >= Main.maxTilesX || ty >= Main.maxTilesY
                        || !Main.tile[tx, ty].active()) { p.SendErrorMessage("Párate sobre un bloque sólido."); break; }
                    if (datos.Tesoros.Any(t => t.X == tx && t.Y == ty)) { p.SendErrorMessage("Ya hay un tesoro ahí."); break; }
                    if (!Cobrar(p, oculto)) break;
                    datos.Tesoros.Add(new Tesoro { X = tx, Y = ty, Cantidad = oculto });
                    Guardar();
                    TSPlayer.All.SendInfoMessage($"{p.Name} enterró un tesoro de {Formato(oculto)}.");
                    break;
                case "prestar":
                case "duelo":
                case "recompensa":
                    if (x.Count != 3 || !Cantidad(x[2], out long monto)) { p.SendErrorMessage($"/gw {sub} <jugador> <cantidad>"); break; }
                    var otro = Objetivo(p, x[1]);
                    if (otro == null) break;
                    if (sub == "recompensa")
                    {
                        if (!Cobrar(p, monto)) break;
                        datos.Recompensas.TryGetValue(otro.Account.Name, out long previa);
                        datos.Recompensas[otro.Account.Name] = previa + monto;
                        Guardar();
                        TSPlayer.All.SendInfoMessage($"Recompensa por {otro.Name}: {Formato(previa + monto)} (PvP).");
                        break;
                    }
                    ofertas[otro.Account.Name] = (sub, p.Account.Name, monto, DateTime.UtcNow.AddSeconds(60));
                    otro.SendInfoMessage(sub == "duelo"
                        ? $"{p.Name} te reta a duelo por {Formato(monto)} cada uno. /gw aceptar"
                        : $"{p.Name} te presta {Formato(monto)} al {cfg.InteresPorHora}% por hora. /gw aceptar");
                    p.SendSuccessMessage("Oferta enviada (60 s).");
                    break;
                case "donar":
                    if (x.Count != 2 || !Cantidad(x[1], out long don)) { p.SendErrorMessage("/gw donar <cantidad>"); break; }
                    if (!Cobrar(p, don)) break;
                    datos.Donado += don;
                    if (datos.Donado >= cfg.MetaDonaciones)
                    {
                        datos.Donado = 0;
                        foreach (var j in Conectados())
                            foreach (int b in new[] { 2, 5, 3, 257 }) j.SetBuff(b, 36000, true);
                        TSPlayer.All.SendSuccessMessage("¡Meta de donaciones! Bendición para todo el servidor.");
                    }
                    else TSPlayer.All.SendInfoMessage($"{p.Name} donó {Formato(don)}: {Formato(datos.Donado)} / {Formato(cfg.MetaDonaciones)}");
                    Guardar();
                    break;
                default:
                    p.SendInfoMessage("Poderes: comida, vida, subasta, lluvia, midas, golem, impuesto, decreto <tipo>");
                    p.SendInfoMessage("Social: top, donar, tesoro, recompensa, duelo, prestar, aceptar, pagar, deudas");
                    p.SendInfoMessage("Cantidades: 5 = 5 oro, 2pt = platino, 50pl = plata, 30c = cobre");
                    break;
            }
        }
    }
}