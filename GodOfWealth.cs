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
            ["comida"] = 20_000, ["vida"] = 50_000, ["sub