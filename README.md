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
- Solo avisa una vez si la batería baja del **15 %**.
- **Detecta qué mando es** (Xbox One, One S, Elite, Series X|S...) y si va por Bluetooth o por el adaptador, y lee la batería de la forma que toca.
- Con el adaptador inalámbrico Xbox, permite **bajar, subir o apagar la luz del botón Xbox** (clic derecho → *Luz del mando*). Recuerda lo elegido y lo aplica cada vez que se conecta el mando.
- **Se inicia sola con Windows** y apenas consume recursos.
- Pasa el ratón por encima para ver el nivel en texto. Clic izquierdo: vuelve a leer la batería. Clic derecho: *Actualizar ahora*, *Luz del mando*, *Iniciar con Windows* y *Salir*.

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
  - con el adaptador inalámbrico Xbox para Windows (probado con un mando de Xbox One, `PID 02EA`)
- No hace falta instalar .NET: el `.exe` lo lleva incluido.

## Cómo funciona

**Por Bluetooth.** El mando publica por Bluetooth LE el servicio estándar **Battery Service** (`0x180F`) con la característica **Battery Level** (`0x2A19`). La app la lee con las APIs de Bluetooth de Windows y se suscribe a sus notificaciones. Además comprueba el estado cada minuto por si se pierde algún aviso. Por esta vía solo lee datos: lo único que cambia es activar las notificaciones estándar de batería.

**Con el adaptador inalámbrico Xbox.** El mando no usa Bluetooth, así que la app lee el informe de batería que da Windows (`Windows.Gaming.Input`). Con esta conexión el nivel es aproximado: cambia a saltos, no de uno en uno.

El brillo de la luz se cambia con la orden de LED del protocolo de los mandos Xbox (GIP), a través de `\\.\XboxGIP`. Windows no documenta esa vía, así que una actualización futura podría dejarla sin efecto; la batería no depende de ella.

Si hay un mando conectado por cada vía, se muestra el de Bluetooth.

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
