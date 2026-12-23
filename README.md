# DbScaffolder

DbScaffolder ayuda a preparar bases de datos de prueba a partir de una base de referencia. Genera archivos con la estructura seleccionada y, si se desea, datos de catálogos pequeños para que los entornos de prueba partan de una base común y actualizada.

La herramienta consulta la base de referencia, pero no la modifica. Tampoco crea ni restaura por sí sola la base de destino: entrega los archivos necesarios para que el equipo los revise y los utilice en su proceso habitual.

## ¿Para qué sirve?

- Preparar la estructura de una base de pruebas sin reconstruirla manualmente.
- Mantener en un solo lugar los cambios necesarios para actualizar esa estructura.
- Incluir datos de catálogos seleccionados, como estados o tipos, cuando son necesarios para probar una aplicación.
- Revisar qué archivos se generarían y comprobar si los existentes siguen al día.

DbScaffolder es útil para equipos que necesitan que sus entornos de desarrollo, pruebas e integración se parezcan entre sí y a la base de referencia.

## Compatibilidad

Funciona con bases de datos **SQL Server** y **PostgreSQL**. Hay paquetes para **Windows x64** y **Linux x64** en [Releases](https://github.com/Erdu-EC/Db-Scaffolder/releases). No necesitas instalar .NET para ejecutar los paquetes publicados.

## Cómo empezar

1. Descarga y descomprime el paquete de tu sistema operativo desde [Releases](https://github.com/Erdu-EC/Db-Scaffolder/releases).
2. Crea un archivo `database.manifest.json` en la carpeta desde la que ejecutarás la herramienta. Indica el motor, la conexión a la base de referencia, qué objetos quieres incluir y dónde guardar los resultados. Por ejemplo:

   ```json
   {
     "databaseEngine": "SqlServer",
     "connectionString": "%DB_REFERENCE%",
     "outputDir": "generated",
     "databaseObjects": {
       "Sales": ["Order"]
     },
     "seedData": {
       "Reference": ["OrderStatus"]
     }
   }
   ```

   En este ejemplo, `DB_REFERENCE` es una variable de entorno con la conexión. Usa `Postgres` para PostgreSQL. Reemplaza los esquemas y nombres de ejemplo por los de tu base de datos; la cuenta debe tener permiso para leer la base de referencia. Para más opciones, consulta el [esquema del manifiesto](database.manifest.schema.json).
3. Abre una terminal en la carpeta donde descomprimiste la herramienta y ejecuta primero `plan` para revisar los objetos seleccionados. Después ejecuta `extract` para generar o actualizar los archivos:

   ```sh
   DbScaffolder plan --manifest ruta/al/database.manifest.json
   DbScaffolder extract --manifest ruta/al/database.manifest.json
   ```

   En Windows, usa `DbScaffolder.exe` en lugar de `DbScaffolder`. Si el manifiesto está en la carpeta actual, puedes omitir `--manifest ruta/al/database.manifest.json`.

Los archivos aparecen en la carpeta indicada por `outputDir`: `schema/app` contiene los objetos seleccionados, `schema/dependencies` las dependencias necesarias y `seeds` los datos de las tablas indicadas en `seedData`. `extract` sincroniza esas carpetas y puede eliminar de ellas archivos generados que ya no correspondan a la configuración; revisa los cambios antes de incorporarlos al proyecto.

Para usos habituales:

- `plan` muestra una vista previa sin escribir archivos.
- `check` comprueba si los archivos actuales coinciden con la base; no los modifica y devuelve código `1` si encuentra diferencias.
- `extract` genera o actualiza los scripts DDL y los datos seleccionados.
- `scaffold` genera o regenera las clases de entidades y el `DbContext` de EF Core a partir de la base de referencia.
- `sync` ejecuta `scaffold` y después actualiza los scripts DDL y datos.

## Generar entidades y DbContext de EF Core

Si tu aplicación usa EF Core, puedes pedir a DbScaffolder que genere también las clases C# de las entidades y el `DbContext`. Añade una configuración `scaffold` al manifiesto, además de la conexión:

```json
{
  "databaseEngine": "SqlServer",
  "connectionString": "%DB_REFERENCE%",
  "outputDir": "generated",
  "scaffold": [
    {
      "name": "Mi aplicación",
      "projectPath": "../MiApp.Infrastructure/MiApp.Infrastructure.csproj",
      "startupProject": "../MiApp.Api/MiApp.Api.csproj",
      "outputDir": "Data/Entities/Generated",
      "contextDir": "Data/Context",
      "contextName": "ApplicationDbContext",
      "entityNamespace": "MiApp.Infrastructure.Data.Entities",
      "contextNamespace": "MiApp.Infrastructure.Data.Context",
      "schemas": {
        "Sales": ["Order", "OrderLine"]
      }
    }
  ]
}
```

`projectPath` indica el proyecto donde se guardará el código generado y `startupProject` el proyecto de inicio que usa `dotnet ef`. Ambas rutas son relativas al manifiesto; `outputDir` y `contextDir` son carpetas dentro del proyecto indicado por `projectPath`. Para resolver `connectionString` con `Name=`, DbScaffolder usa primero el `startupProject` global del manifiesto; si no está definido, usa el `startupProject` de esta configuración. Así puedes resolver la conexión desde un AppHost de Aspire y mantener el proyecto API como startup de EF. En `schemas`, especifica las tablas que quieres generar. Si omites `schemas` o lo dejas vacío, se seleccionan todas las tablas y vistas de la base; una lista de tablas vacía para un esquema selecciona todo ese esquema.

`entityNamespace` y `contextNamespace` son opcionales: permiten elegir por separado el namespace de las entidades y el del `DbContext`. Si se omiten, `dotnet ef` determina los namespaces según el proyecto y las carpetas de salida.

Para resolver `Name=<clave>`, DbScaffolder sigue el patrón de EF Tools: invoca el entry point del startup, captura el host una vez construido y lee su `IConfiguration`; el proyecto de inicio es quien compone la configuración y sus fuentes. El host no se inicia. DbScaffolder usa por defecto el nombre del ensamblado del startup como identidad de aplicación, de modo que defaults como User Secrets busquen la configuración asociada al proyecto correcto. Los recursos de Aspire no se inician ni se provisionan en este proceso.

Ejecuta `scaffold` para generar solo el código EF Core:

```sh
DbScaffolder scaffold --manifest ruta/al/database.manifest.json
```

Necesitas tener `dotnet-ef` disponible y los proyectos configurados con EF Core y el proveedor correspondiente (SQL Server o PostgreSQL), además de compilarlos previamente. DbScaffolder usa `--no-build` y reemplaza con `--force` los archivos generados en las carpetas indicadas; por eso conviene reservar esas carpetas para el código generado. Este comando no actualiza la carpeta de scripts indicada por `outputDir` en la raíz del manifiesto. Para regenerar el código EF Core y actualizar también esos scripts, usa `sync`.

## Ten en cuenta

DbScaffolder solo lee la base de referencia: no crea ni modifica una base de destino. Los datos de las tablas seleccionadas en `seedData` se escriben en archivos, así que limita esa selección a catálogos pequeños y revisa el contenido antes de compartirlo o guardarlo en un repositorio. No guardes credenciales en el manifiesto; usa una variable de entorno o la configuración segura de tu proyecto. Ejecuta `DbScaffolder --help` para ver las opciones disponibles.
