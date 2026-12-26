# Xbox Controller Battery (Windows)

**English** | [Castellano](#batería-mando-xbox-windows)

Small Windows system tray app that shows the **battery level of your Xbox controller**, connected over **Bluetooth** or with the official **Xbox Wireless Adapter**.

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6) ![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)

## What it does

- Shows an icon next to the clock with the **battery percentage**:
  - green above 40 %
  - orange from 16 % to 40 %
  - red at 15 % or below
  - grey with "–" when the controller is off
- **Detects which controller it is** (Xbox One, One S, Elite, Series X|S...) and whether it uses Bluetooth or the adapter, and reads the battery accordingly.
- With the Xbox Wireless Adapter, lets you **dim, brighten or turn off the Xbox button light** (right-click → *Controller light*). Your choice is remembered and applied each time the controller connects.
- With several controllers, the menu lists them all and the icon shows the lowest one.
- Estimates the **time left** once it has seen the battery drop for a while.
- Warns you once when the battery is low: at 15 % by default, adjustable or off.
- With the adapter, the **Xbox button blinks non-stop at 10 %**, so you notice it in full-screen games. Can be turned off.
- **Night mode**: dims or turns off the light between the hours you choose.
- Tells you when there is a **new version**. It never downloads or installs anything by itself.
- In **English and Spanish**, following the Windows language or your choice.
- **Starts with Windows** and uses very few resources.
- Hover to see the level as text. Left-click to read the battery again. Right-click for the menu.

## Installation

1. Download `XboxBatteryTray.exe` from [Releases](../../releases/latest).
2. Double-click it. The program is not signed, so Windows may show *"Windows protected your PC"*: click **More info** → **Run anyway**.
3. Answer **Yes** when asked to install.

It installs for your user only, without administrator rights, in `%LOCALAPPDATA%\Programs\XboxBatteryTray`. If you answer **No**, it runs this once without installing anything.

**Update:** download the new version and open it; it offers to replace the installed one.

**Uninstall:** Settings → Apps → Installed apps → *Batería Mando Xbox* → Uninstall.

## Requirements

- Windows 10 (2004 or later) or Windows 11.
- An Xbox controller connected in one of these ways:
  - Bluetooth (tested with an Xbox Series X|S controller, model 1914, firmware 5.23)
  - Xbox Wireless Adapter for Windows (tested with an Xbox One S controller, `PID 02EA`)
- No need to install .NET: it is included in the `.exe`.

## How it works

- **Bluetooth:** reads the standard Battery Level characteristic (`0x2A19`) of the Battery Service (`0x180F`).
- **Xbox Wireless Adapter:** reads the battery report from `Windows.Gaming.Input`. The level is approximate: it changes in steps.
- **Light:** sends the LED command of the Xbox controller protocol (GIP) through `\\.\XboxGIP`. Windows does not document this route, so a future update could break it; the battery reading does not depend on it. Message format checked against [xbledctl](https://github.com/Leclowndu93150/xbledctl).

- **New versions:** once a day it asks GitHub for the latest release. No personal data is sent. Turn it off with *Notify about new versions*.

Not possible: turning the controller off from the app. Windows rejects that command.

## Build from source

Install the [.NET SDK](https://dotnet.microsoft.com/download) (8 or later) and run `build.bat`. The executable is created at `dist\XboxBatteryTray.exe`.

---

# Batería Mando Xbox (Windows)

Pequeña app para la bandeja del sistema de Windows que muestra la **batería del mando Xbox** conectado por **Bluetooth** o con el **adaptador inalámbrico Xbox** oficial.

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6) ![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)

## Qué hace

- Muestra un icono junto al reloj con el **porcentaje de batería**:
  - verde por encima del 40 %
  - naranja entre el 16 % y el 40 %
  - rojo en el 15 % o menos
  - gris con "–" si el mando está apagado
- Cuando enciendes el mando, **detecta la conexión** y el icono pasa a mostrar la batería, sin notificaciones.
- Con varios mandos, el menú los muestra todos y el icono enseña el que tiene menos batería.
- Calcula el **tiempo restante** cuando ya ha visto bajar la batería durante un tiempo.
- Avisa una vez cuando queda poca batería: al 15 % por defecto, se puede cambiar o quitar.
- Con el adaptador, el **botón Xbox parpadea sin parar al 10 %**, para que lo veas jugando a pantalla completa. Se puede desactivar.
- **Modo noche**: baja o apaga la luz entre las horas que elijas.
- Avisa cuando hay una **versión nueva**. Nunca descarga ni instala nada por su cuenta.
- En **castellano e inglés**, según el idioma de Windows o el que elijas.
- **Detecta qué mando es** (Xbox One, One S, Elite, Series X|S...) y si va por Bluetooth o por el adaptador, y lee la batería de la forma que toca.
- Con el adaptador inalámbrico Xbox, permite **bajar, subir o apagar la luz del botón Xbox** (clic derecho → *Luz del mando*). Recuerda lo elegido y lo aplica cada vez que se conecta el mando.
- **Se inicia sola con Windows** y apenas consume recursos.
- Pasa el ratón por encima para ver el nivel en texto. Clic izquierdo: vuelve a leer la batería. Clic derecho: menú.

## Instalación

1. Descarga `XboxBatteryTray.exe` desde la sección [Releases](../../releases/latest).
2. Haz doble clic en él. Como el programa no está firmado, Windows puede mostrar el aviso
   *"Windows protegió su PC"*: pulsa **Más información** → **Ejecutar de todas formas**.
3. Responde **Sí** a la pregunta de instalar.

Se instala solo para tu usuario, sin permisos de administrador:

- en `%LOCALAPPDATA%\Programs\XboxBatteryTray`
- con un acceso directo en el menú Inicio
- con inicio automático al arrancar Windows

Si en la pregunta eliges **No**, la app se abre esta vez sin instalar nada.

> Consejo: si no ves el icono, pulsa la flechita **^** junto al reloj y arrastra el icono a la barra de tareas para que se vea siempre.

### Actualizar

Descarga la versión nueva y ábrela: te preguntará si quieres reemplazar la instalada.

### Desinstalar

**Configuración → Aplicaciones → Aplicaciones instaladas → Batería Mando Xbox → Desinstalar.**

## Requisitos

- Windows 10 (2004 o posterior) o Windows 11.
- Un mando Xbox conectado de una de estas formas:
  - por Bluetooth (probado con el mando Xbox Series X|S, modelo 1914, firmware 5.23)
  - con el adaptador inalámbrico Xbox para Windows (probado con un mando de Xbox One S, `PID 02EA`)
- No hace falta instalar .NET: el `.exe` lo lleva incluido.

## Cómo funciona

**Por Bluetooth.** El mando publica por Bluetooth LE el servicio estándar **Battery Service** (`0x180F`) con la característica **Battery Level** (`0x2A19`). La app la lee con las APIs de Bluetooth de Windows y se suscribe a sus notificaciones. Además comprueba el estado cada minuto por si se pierde algún aviso. Por esta vía solo lee datos: lo único que cambia es activar las notificaciones estándar de batería.

**Con el adaptador inalámbrico Xbox.** El mando no usa Bluetooth, así que la app lee el informe de batería que da Windows (`Windows.Gaming.Input`). Con esta conexión el nivel es aproximado: cambia a saltos, no de uno en uno.

El brillo de la luz se cambia con la orden de LED del protocolo de los mandos Xbox (GIP), a través de `\\.\XboxGIP`. Windows no documenta esa vía, así que una actualización futura podría dejarla sin efecto; la batería no depende de ella.

**Versiones nuevas.** Una vez al día pregunta a GitHub cuál es la última release. No envía datos personales. Se quita con *Avisar de versiones nuevas*.

No es posible apagar el mando desde la app: Windows rechaza esa orden.

Limitación: por Bluetooth el mando no informa de si se está cargando, solo del porcentaje.

## Compilar desde el código

Necesitas el [SDK de .NET](https://dotnet.microsoft.com/download) (8 o posterior).

```bat
build.bat
```

o directamente:

```bat
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist
```

El ejecutable queda en `dist\XboxBatteryTray.exe`.

Modo prueba, sin icono (escribe el estado en un archivo y termina):

```bat
XboxBatteryTray.exe --test resultado.txt
```
