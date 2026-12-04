# DbScaffolder

DbScaffolder genera scripts DDL de una base de datos de referencia para preparar bases de prueba, por ejemplo, en pruebas de integración. También puede extraer datos de tablas de catálogo seleccionadas. La herramienta admite **SQL Server** y **PostgreSQL** y solo lee de la base de referencia; para SQL Server solicita además una conexión de solo lectura.

## Descargar

Descarga el archivo correspondiente a tu sistema operativo desde [Releases](https://github.com/Erdu-EC/Db-Scaffolder/releases):

- Windows x64: `DbScaffolder-win-x64.zip`
- Linux x64: `DbScaffolder-linux-x64.tar.gz`

Son publicaciones autocontenidas: no necesitas instalar .NET. Descomprime el archivo y ejecuta `DbScaffolder.exe` en Windows o `./DbScaffolder` en Linux.

## Configurar

Crea un archivo `schema.manifest.json`. Las rutas del manifiesto son relativas a su ubicación. Este ejemplo selecciona una tabla de aplicación y una tabla pequeña de catálogo:

```json
{
  "databaseEngine": "SqlServer",
  "connectionString": "Name=Integration",
  "startupProject": "../MyApp/MyApp.csproj",
  "outputDir": "generated",
  "databaseObjects": {
    "Sales": ["Order"]
  },
  "seedData": {
    "Reference": ["OrderStatus"]
  },
  "followForeignKeys": false,
  "includeTriggers": true
}
```

Configura `ConnectionStrings:Integration` en la configuración del proyecto indicado por `startupProject`. Para resolver `Name=`, DbScaffolder construye el proyecto e invoca su punto de entrada hasta que se construye el host, siguiendo el patrón de EF Tools; obtiene `IConfiguration` de los servicios de ese host, por lo que también se respetan User Secrets, proveedores personalizados y la configuración que agregue la propia aplicación. La resolución se ejecuta en un proceso auxiliar administrado, así el CLI puede conservar NativeAOT; el host no se inicia ni se ejecutan sus servicios en segundo plano. `startupProject` y el SDK de .NET solo se necesitan cuando `Name=` debe resolverse desde la configuración del proyecto: una cadena literal o una variable `ConnectionStrings__<clave>` no necesita el SDK. También puedes poner la cadena directamente en `connectionString`; las variables con formato `%NOMBRE_VARIABLE%` se expanden. Evita guardar credenciales en el manifiesto o en el control de versiones.

`databaseEngine` debe ser `SqlServer` o `Postgres`. Declara al menos un objeto entre `databaseObjects`, `seedData` y los objetos enumerados en `scaffoldConfig`. Para validar la configuración y las opciones disponibles, consulta [`schema.manifest.schema.json`](schema.manifest.schema.json).

### Selección de objetos

- `databaseObjects` indica por esquema las tablas o vistas que usa directamente tu aplicación. Sus dependencias se detectan automáticamente.
- `excludeDatabaseObjects` declara objetos que ya existen en el destino. No se generan ni se recorren sus dependencias.
- `seedData` selecciona tablas cuyos datos se exportan como scripts de inserción; está pensado para catálogos pequeños (hasta 50.000 filas por tabla). Esas tablas también se incluyen como objetos de aplicación. Las filas se ordenan según sus claves foráneas entre las tablas semilla.
- `scaffoldConfig` acepta la ruta a un `scaffold.config.json` de EF Core. Las tablas y vistas listadas allí se añaden a los objetos de aplicación.
- `followForeignKeys` (por defecto `false`) incluye también las tablas referenciadas por claves foráneas.
- `includeTriggers` (por defecto `true`) incluye los triggers de las tablas y vistas seleccionadas, junto con los objetos que estos referencien.

## Usar

Ejecuta los comandos desde cualquier directorio. Si no indicas `--manifest`, la CLI usa `schema.manifest.json` en el directorio actual; también puedes indicar otra ruta:

```sh
# Ver qué objetos se generarían, sin escribir archivos
DbScaffolder plan

# Generar o sincronizar los scripts
DbScaffolder extract --manifest path/to/schema.manifest.json

# Comprobar si los scripts existentes están actualizados
DbScaffolder check --manifest path/to/schema.manifest.json
```

En Windows reemplaza `DbScaffolder` por `DbScaffolder.exe`. `-m` es la forma corta de `--manifest`. `extract` crea o actualiza los archivos y elimina únicamente los archivos generados que ya no correspondan a la configuración. La salida se organiza así:

```text
generated/
├── schema/
│   ├── app/            # objetos declarados por el proyecto
│   └── dependencies/   # dependencias encontradas
└── seeds/              # datos de las tablas de seedData
```

El prefijo numérico de cada archivo de esquema indica su ronda de dependencias. Los scripts de una misma ronda se distinguen por el nombre calificado del objeto. Los archivos de datos llevan el prefijo `S` (por ejemplo, `S001_App.Account.sql`) y sus rondas se calculan según sus claves foráneas.

`check` no modifica archivos y devuelve el código de salida `1` si encuentra diferencias; sirve para comprobar los scripts en CI. `plan` muestra el plan sin leer las definiciones de los objetos ni escribir archivos. Usa `--help` para ver la ayuda, `-m` como forma corta de `--manifest` y `--color auto|always|never` para controlar el color de la salida.
