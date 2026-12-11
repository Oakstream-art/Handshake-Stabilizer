# Handshake Stabilizer V3

[Read in English](README.md) · [Últimas Versiones (Releases)](https://github.com/Oakstream-art/Handshake-Stabilizer/releases)

**Handshake Stabilizer** es una herramienta gratuita y de código abierto para Windows que suaviza temblores de mano en tiempo real—pensada para ayudar a personas con temblores neurológicos o físicos a usar Windows, dibujar/editar (ej. Photoshop) y jugar **juegos offline de un jugador**.

- **100% Local y Privado:** Sin internet, sin telemetría, sin cuentas.
- **Portable para USB:** Un único archivo `.exe` liviano (`~109 KB`), sin instalador.
- **Apto para PCs antiguas:** Usa `< 0.2%` de CPU y `< 0.05 ms` de latencia.

![Handshake Stabilizer V3 — Temblor Crudo (Rojo) vs. Salida Estabilizada (Verde)](assets/preview.png)

[▶ Ver Video Demo (MP4)](assets/demo.mp4)

> **⚠️ Aviso Importante (Anti-Cheat y Juegos Online):**  
> Esta aplicación fue creada para ayudar en **Windows y juegos offline de un jugador**. Debido a que intercepta el movimiento del mouse (especialmente en el modo **Gaming (Driver Interception)**), los sistemas anti-cheat de juegos online pueden detectarlo como trampa (cheat) y banear la cuenta. **Su uso en juegos online queda estrictamente bajo tu propia responsabilidad.**

---

## Inicio Rápido (3 Pasos)

1. Descargá el último `HandshakeStabilizer.exe` desde [GitHub Releases](https://github.com/Oakstream-art/Handshake-Stabilizer/releases) (o compilalo) y abrilo con doble clic.
2. Hacé clic en **Auto-Calibrar (6 pasos)** y seguí los círculos en pantalla, **o** ajustá los 3 controles simples:
   - **Fuerza general** — Cuánto temblor querés quitar.
   - **Respuesta y fluidez** — Qué tan rápido responde al mover fuerte.
   - **Estabilidad al clickear** — Firmeza extra mientras mantenés apretado Click Izquierdo o Derecho.
3. Presioná **`F8`** en cualquier momento (incluso dentro de un juego) para encender o apagar (**ON / OFF**).
4. Hacé clic en **Actualizar** en la barra superior (o en la bandeja) cuando quieras verificar si hay una versión nueva en GitHub.

### Pasar de V2 a V3 (Sin Perder tus Datos ni Ajustes)
Copiá **`settings.json`** y **`user_model.json`** desde tu carpeta de V2 hacia la misma carpeta donde pongas `HandshakeStabilizer.exe` V3. Todos tus sliders, perfiles y frecuencias aprendidas se conservan automáticamente.

### Cómo leer el Lienzo
- **Línea Roja:** Movimiento crudo de tu mano (sin click)
- **Línea Azul:** Movimiento crudo de tu mano manteniendo un click
- **Línea Verde:** Salida suavizada

---

## Modos Escritorio y Gaming

- **Escritorio y Apps:** Ideal para Windows, navegar, Photoshop y juegos 2D/cursor.
- **Gaming 3D (Hook Windows):** Para juegos 3D estándar (desactivá *Raw Input* en las opciones del juego si existe).
- **Gaming (Driver Interception):** Para juegos 3D offline que ignoran el mouse de Windows.
  > **Nota:** Los archivos del driver de terceros (`interception.dll` / `install-interception.exe`) **NO se incluyen** en este repositorio. Se descargan directo desde el autor original:
  1. Descargá `Interception.zip` desde [oblitum/Interception Releases](https://github.com/oblitum/Interception/releases).
  2. Ejecutá `install-interception.exe /install` como **Administrador** y **reiniciá Windows**.
  3. Copiá `library\x64\interception.dll` en la misma carpeta que `HandshakeStabilizer.exe`.

*(Podés quitarlo en cualquier momento con `install-interception.exe /uninstall` + reinicio.)*

---

<details>
<summary><strong>Controles Avanzados y Funciones Inteligentes (Clic para desplegar)</strong></summary>

### Funciones Inteligentes V3 (Activas por defecto)
- **Auto-Adaptación en tiempo real:** Sube el suavizado automáticamente cuando detecta temblor, manteniendo un piso protector suave en calma.
- **Cancelación de frecuencia (WFLC):** Detecta la frecuencia del temblor en Hz (X e Y) y cancela la onda sin frenar curvas suaves.
- **Aprendizaje continuo automático (`user_model.json`):** Aprende tu perfil a largo plazo en `< 4 KB` (ignorando pausas sin mover y movimientos limpios). Podés usar **Congelar modelo** o **Reiniciar modelo** cuando quieras.

### Sliders del Modo Avanzado
| Ajuste | Qué hace |
| :--- | :--- |
| **Estabilidad Izq/Der (`MinCutoff X`)** | Más bajo = quita más temblor horizontal. |
| **Estabilidad Arriba/Abajo (`MinCutoff Y`)** | Más bajo = quita más temblor vertical. |
| **Velocidad de respuesta (`Beta`)** | Más alto = menos lag en movimientos rápidos. |
| **Precisión en mov. lento** | Reduce el lag al apuntar despacio hacia botones chicos o menús. |
| **Suavizado mínimo en calma** | Mantiene un piso protector en calma para evitar temblores por tensión al clickear. |
| **Zonas muertas Izq/Der y Arr/Abj** | Radio elíptico (px) que ignora temblores chicos sin deformar curvas. |
| **Refuerzo Click Izquierdo / Derecho** | Suavizado extra independiente al mantener Click Izquierdo o Derecho. |
| **Zona muerta / Pausa / Margen de click** | Evita que el cursor se corra del botón justo al apretar el click. |
| **Sensibilidad de apuntado 3D** | Multiplicador de velocidad de giro en modos Gaming 3D. |

</details>

---

## Compilar desde el Código Fuente

Solo requiere Windows y el compilador integrado de .NET Framework 4.x (sin Visual Studio):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Créditos y Licencia

- **Licencia:** [Licencia MIT](LICENSE)
- **Filtro 1€:** Casiez, G., Roussel, N., & Vogel, D. (CHI 2012)
- **Cancelación WFLC:** Riviere, C. N., Rader, R. S., & Thakor, N. V. (IEEE 1998)
- **Driver Externo Opcional:** [oblitum/Interception](https://github.com/oblitum/Interception) por Francisco Lopes (proyecto de terceros, descargado por separado)
