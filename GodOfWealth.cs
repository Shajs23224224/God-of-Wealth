using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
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
            new Nivel("Bronze",        10_000,  5, 11),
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
        int tick;
        readonly Random azar = new(