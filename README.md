# DbScaffolder

DbScaffolder genera scripts DDL de una base de datos de referencia para preparar bases de prueba, por ejemplo, en pruebas de integración. También puede extraer datos de tablas de catálogo seleccionadas. La herramienta admite **SQL Server** y **PostgreSQL** y solo lee de la base de referencia; para SQL Server solicita además una conexión de solo lectura.

## Descargar

Descarga el archivo correspondiente a tu sistema operativo desde [Releases](https://github.com/Erdu-EC/Db-Scaffolder/releases):

- Windows x64: `DbScaffolder-win-x64.zip`
- Linux x64: `DbScaffolder-linux-x64.tar.gz`

Son publicaciones autocontenidas: no necesitas instalar .NET. Descomprime el archivo y ejecuta `DbScaffolder.exe` en Windows o `./DbScaffolder` en Linux.

## Configurar

Crea un archivo `database.manifest.json`. Las rutas del manifiesto son relativas a su ubicación. Este ejemplo selecciona una tabla de aplicación y una tabla pequeña de catálogo:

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
  "scaffold": [
    {
      "name": "Main API",
      "projectPath": "../MyApp.Infrastructure",
      "startupProject": "../MyApp.Api",
      "outputDir": "Data/Entities/Generated",
      "contextDir": "Data/Context",
      "contextName": "ApplicationDbContext",
      "schemas": {
        "Sales": ["Order", "OrderLine"],
        "Reference": []
      }
    }
  ],
  "followForeignKeys": false,
  "includeTriggers": true
}
```

Configura `ConnectionStrings:Integration` en la configuración del proyecto indicado por `startupProject`. Para resolver `Name=`, DbScaffolder construye el proyecto e invoca su punto de entrada hasta que se construye el host, siguiendo el patrón de EF Tools; obtiene `IConfiguration` de los servicios de ese host, por lo que también se respetan User Secrets, proveedores personalizados y la configuración que agregue la propia aplicación. La resolución se ejecuta en un proceso auxiliar administrado, así el CLI puede conservar NativeAOT; el host no se inicia ni se ejecutan sus servicios en segundo plano. `startupProject` y el SDK de .NET solo se necesitan cuando `Name=` debe resolverse desde la configuración del proyecto: una cadena literal o una variable `ConnectionStrings__<clave>` no necesita el SDK. También puedes poner la cadena directamente en `connectionString`; las variables con formato `%NOMBRE_VARIABLE%` se expanden. Evita guardar credenciales en el manifiesto o en el control de versiones.

`databaseEngine` debe ser `SqlServer` o `Postgres`. Declara al menos un objeto entre `databaseObjects`, `seedData` y los objetos seleccionados por `scaffold`. Para validar la configuración y las opciones disponibles, consulta [`database.manifest.schema.json`](database.manifest.schema.json).

### Selección de objetos

- `databaseObjects` indica por esquema las tablas o vistas que usa directamente tu aplicación. Sus dependencias se detectan automáticamente.
- `excludeDatabaseObjects` declara objetos que ya existen en el destino. No se generan ni se recorren sus dependencias.
- `seedData` selecciona tablas cuyos datos se exportan como scripts de inserción; está pensado para catálogos pequeños (hasta 50.000 filas por tabla). Esas tablas también se incluyen como objetos de aplicación. Las filas se ordenan según sus claves foráneas entre las tablas semilla.
- `scaffold` acepta una lista de configuraciones para una herramienta externa que ejecute `dotnet ef dbcontext scaffold`. Cada entrada define el proyecto, contexto, rutas de salida y esquemas/tablas; una lista de tablas vacía selecciona todo el esquema, y omitir `schemas` selecciona todas las tablas y vistas. Los objetos seleccionados también se generan como objetos de aplicación en los scripts DDL. Las rutas `projectPath` y `startupProject` son relativas al manifiesto.
- `followForeignKeys` (por defecto `false`) incluye también las tablas referenciadas por claves foráneas.
- `includeTriggers` (por defecto `true`) incluye los triggers de las tablas y vistas seleccionadas, junto con los objetos que estos referencien.

### Regenerar entidades de EF Core

El comando `scaffold` ejecuta `dotnet ef dbcontext scaffold` una vez por cada elemento de `scaffold`. Requiere que `dotnet-ef` esté disponible para `dotnet`, que los proyectos tengan las dependencias de EF Core y del proveedor configuradas y que estén compilados, porque se usa `--no-build`. La cadena de conexión se toma de `connectionString`; si usa `Name=`, se resuelve desde el `startupProject` de cada configuración (o desde una variable `ConnectionStrings__<clave>`). Las rutas de `projectPath` y `startupProject` son relativas al manifiesto, mientras que `outputDir` y `contextDir` son relativas al proyecto de destino. Este comando regenera código fuente; no genera los scripts DDL de `outputDir` del manifiesto.

```sh
DbScaffolder scaffold --manifest path/to/database.manifest.json
```

El comando aplica `--force`, `--no-build` y `--no-onconfiguring`; si falla alguna ejecución, devuelve el código de salida `4`. No elimina archivos generados antiguos que ya no correspondan a los filtros actuales.

## Usar

Los comandos son explícitos: `plan` muestra una vista previa, `check` compara sin escribir, `extract` sincroniza los scripts DDL/datos, `scaffold` regenera el código EF Core y `sync` ejecuta ambos pasos de escritura. Ejecuta los comandos desde cualquier directorio. Si no indicas `--manifest`, se usa `database.manifest.json` en el directorio actual.

Flujo habitual: usa `sync` para regenerar primero el código EF Core y luego sincronizar los scripts DDL y datos semilla en una sola operación. Si el paso de EF falla, los scripts no se actualizan; si el paso DDL falla, los cambios de código EF ya generados permanecen. En CI, usa `check` para detectar scripts desactualizados; no ejecuta `dotnet ef`.

```sh
# Vista previa del plan DDL, sin escribir archivos
DbScaffolder plan

# Regenerar los modelos EF Core (solo cuando sea necesario)
DbScaffolder scaffold --manifest path/to/database.manifest.json

# Regenerar modelos EF y sincronizar DDL/datos en una sola operación
DbScaffolder sync --manifest path/to/database.manifest.json

# Sincronizar los scripts DDL y datos semilla
DbScaffolder extract --manifest path/to/database.manifest.json

# Comprobar en CI si los scripts están actualizados
DbScaffolder check --manifest path/to/database.manifest.json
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
