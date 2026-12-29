# GodOfWealth 1.0.0: guía completa

Plugin para TShock 6.2.1 (Terraria 1.4.5.8). Quien tenga el permiso `Godofwealth` o haya confirmado la raza externa `GOW` de ORIGINS gana poder según sus monedas.

**Estado:** código sin compilar ni probar. El zip no trae el `.dll`; se genera con los pasos de abajo.

## 1. Archivos
| Archivo | Para qué |
|---|---|
| `GodOfWealth.cs` | Código del plugin |
| `GodOfWealth.csproj` | Proyecto .NET 9 |
| `.github/workflows/compilar.yml` | Compila en GitHub |
| `compilar.yml` | Copia visible del anterior (algunos móviles ocultan `.github`) |
| `config.ejemplo.json` | Ajustes por defecto |
| `PRUEBAS.md` | Lista para probarlo |

## 2. Obtener el .dll
Desde el navegador:
1. Descomprime el zip.
2. Crea un repositorio en github.com y sube `GodOfWealth.cs` y `GodOfWealth.csproj` a la raíz (no dentro de una carpeta).
3. Add file → Create new file, nombre `.github/workflows/compilar.yml`, pega el contenido de `compilar.yml` y guarda.
4. Actions → ejecución más reciente → Artifacts → `GodOfWealth`. Se descarga un zip con el `.dll`.

Con PC y .NET 9 SDK, dentro de la carpeta: `dotnet build -c Release` (queda en `bin/Release/net9.0/`).

## 3. Instalar
1. Haz copia del mundo y de la carpeta `tshock`.
2. Copia `GodOfWealth.dll` a `ServerPlugins/`.
3. En `tshock/sscconfig.json` pon `"Enabled": true`. Los jugadores usarán el personaje guardado en el servidor.
4. Reinicia el servidor.
5. `/group addperm <grupo> Godofwealth` (con G mayúscula). Para auditoría: `Godofwealth.admin`.
6. Cada jugador: `/register <contraseña>` y `/login <contraseña>`.

Los jugadores necesitan Terraria 1.4.5.8. TShock oficial todavía no admite 1.4.6 (consultado el 29/12/2026).

Sin SSC funcionan niveles, buffs, top y bonus por matar. Todo lo que gasta monedas queda bloqueado.

## 4. Riqueza
- Cuentan las monedas del inventario y, si `ContarBancos` está activo, las de alcancía, caja fuerte, fragua y Void Bag.
- Para pagar, las monedas deben estar en el inventario.
- 100 cobre = 1 plata, 100 plata = 1 oro, 100 oro = 1 platino.
- Gastar baja tu riqueza y puede bajarte de nivel.

## 5. Niveles (pasivos)
| Nivel | Riqueza | Bonus al matar | Buffs |
|---|---|---|---|
| 1 Bronce | 1 oro | 5% | Shine |
| 2 Plata | 10 oro | 10% | + Ironskin, Swiftness |
| 3 Oro | 1 platino | 15% | + Regeneration, Mining |
| 4 Platino | 10 platino | 25% | + Endurance, Lifeforce, Wrath |
| 5 Diamante | 100 platino | 40% | + Rage, Dangersense, Spelunker, Heartreach |

Los buffs se renuevan cada 2 s. El bonus es un % extra del valor en monedas del enemigo; las estatuas no cuentan. Al subir de nivel se anuncia en el chat.

## 6. Poderes activos (`/gw <nombre>`)
| Poder | Nivel | Costo | Espera | Efecto |
|---|---|---|---|---|
| comida | 1 | 2 oro | 10 s | Plenty Satisfied 10 min |
| vida | 1 | 5 oro* | 30 s | Lifeforce 5 min y cura 100 |
| lluvia | 1 | 5 oro | 30 s | Daña enemigos cercanos y lluvia de monedas |
| subasta | 2 | 10 oro | 30 s | Un buff al azar 5 min |
| midas | 3 | 10 oro | 120 s | Siguiente golpe (60 s): Midas 20 s y daño extra |
| golem | 3 | 50 oro | 60 s | Baby Slime; en Diamante, Terraprisma |
| impuesto | 4 | 20 oro | 120 s | 30 s curándote al golpear; Slow a rivales PvP cercanos (con tu PvP activo) |
| decreto | 4 | 1 platino | 600 s | `dia`, `noche`, `lluvia`, `despejar`, `meteorito` |
| decreto (invasión) | 4 | 5 platino | 1800 s | `goblins`, `escarcha`, `piratas`, `marcianos` |

\* El precio de `vida` se duplica con cada uso (tope x1024) y vuelve a 5 oro al morir.

El daño crece de forma logarítmica: x1 con 1 oro, x3 con 1 platino, x5 con 100 platino. Base: lluvia 40, midas 100, golem 15.

## 7. Social
Cantidades: `5` o `5o` = 5 oro, `2pt` = platino, `50pl` = plata, `30c` = cobre.

| Comando | Qué hace |
|---|---|
| `/gw` o `/gw info` | Tu riqueza y nivel |
| `/gw top` | Los 5 conectados más ricos |
| `/gw tesoro <cant>` | Entierra monedas bajo tus pies. Al romper ese bloque, las recibe un jugador a 20 bloques o menos |
| `/gw recompensa <jugador> <cant>` | La cobra quien lo golpeó en PvP antes de morir (10 s) |
| `/gw duelo <jugador> <cant>` | Ambos apuestan; el primero que muera pierde. Si uno sale, gana el otro |
| `/gw prestar <jugador> <cant>` | Ofrece un préstamo al 5% por hora |
| `/gw aceptar` | Acepta duelo o préstamo (60 s) |
| `/gw pagar <cuenta> <cant>` | Paga una deuda usando el nombre de cuenta |
| `/gw deudas` | Tus deudas y préstamos |
| `/gw donar <cant>` | Al juntar 5 platino, todos reciben Regeneration, Ironskin, Swiftness y Lucky 10 min |
| `/gw auditoria` | Admin: saltos de 50 platino o más |
| `/gw ayuda` | Resumen |

`aceptar`, `pagar` y `deudas` no requieren el permiso. `/riqueza` es igual que `/gw`.

## 8. Configuración
Se crea sola en `tshock/GodOfWealth/config.json`. Edítala y usa `/reload`. Los importes van en cobre (1 oro = 10000).

| Campo | Significado |
|---|---|
| `Permiso` | Permiso base |
| `NivelesPorPermiso` | Si es `true`, cada nivel exige además `Godofwealth.bronce`, `.plata`, `.oro`, `.platino` o `.diamante` |
| `ContarBancos` | Sumar los bancos |
| `AlertaAuditoria` | Salto que dispara la alerta |
| `InteresPorHora` | % de los préstamos |
| `MetaDonaciones` | Meta del fondo común |
| `Niveles` | Nombre, mínimo, bonus y IDs de buffs (deja 5) |
| `Costos`, `EnfriamientoSegundos` | Por poder |
| `BuffsSubasta` | IDs posibles en la subasta |

IDs: 2 Regeneration, 3 Swiftness, 5 Ironskin, 9 Spelunker, 11 Shine, 104 Mining, 105 Heartreach, 111 Dangersense, 113 Lifeforce, 114 Endurance, 115 Rage, 117 Wrath, 257 Lucky.

Un JSON mal escrito impide cargar el plugin al arrancar.

`tshock/GodOfWealth/datos.json` guarda pagos pendientes, recompensas, deudas, duelos, tesoros y donaciones. Inclúyelo en tus copias. Los duelos cortados por un reinicio se devuelven.

## 9. Límites conocidos
- Vida, maná y velocidad extra los calcula el cliente: se usan buffs.
- No se pueden cambiar precios de tiendas ni añadir slots.
- El golem es una invocación del juego.
- La pérdida de monedas al morir es la normal de Terraria.
- Las deudas no se cobran solas.
- El historial de auditoría en el juego se borra al reiniciar (queda en el log).
- Modificar el inventario desde el servidor puede chocar con movimientos del jugador; vigila duplicaciones.

## 10. Problemas
| Síntoma | Revisa |
|---|---|
| Actions en rojo | Copia las líneas con `error` |
| `/gw` no existe | `.dll` en `ServerPlugins`, TShock 6.2.1, log de arranque |
| Sin buffs | Permiso `Godofwealth` o raza GOW confirmada, sesión iniciada, mínimo 1 oro |
| `/raza elegir GOW` no disponible | Instala la versión actualizada de ORIGINS y solicita `/GOW On <jugador>` |
| "Requiere SSC" | Paso 3 y reiniciar |
| No pueden entrar | Cliente en 1.4.5.8 |