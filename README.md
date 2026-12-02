# SmartProcess AI

Plataforma web de gestión de auditoría interna asistida por inteligencia artificial, desarrollada para **Inversiones Calma**. Digitaliza el registro de tareas y documentos, detecta riesgos con reglas de auditoría y aprendizaje automático, y lleva cada hallazgo por un flujo de aprobación en dos niveles (Jefe y Gerente) con historial y reportes.

Proyecto de la asignatura **Administración de Proyectos**, Universidad Don Bosco, 2026.

![Revisión de hallazgos](docs/capturas/hallazgos.jpg)

## Qué hace

- **Detecta riesgos automáticamente.** Analiza las tareas registradas con ML.NET y los documentos cargados (informe de visita, arqueos, inventario y checklist F-AUDIO-008) con las reglas R-01 a R-06. Cada hallazgo recibe un nivel de riesgo: Bajo, Medio, Alto o Crítico.
- **Aprobación en dos niveles.** El Jefe de Auditoría Operativa revisa primero y el Gerente de Auditoría Interna da la aprobación final. Se puede rechazar con comentario, reactivar y enviar correcciones con documento de respaldo.
- **Trazabilidad.** Cada decisión queda registrada con usuario, nivel, fecha y comentario.
- **Reportes.** Gráfica por nivel de riesgo, filtros por fecha y área, y exportación a PDF y Excel.
- **Acceso por rol.** Auditor, Jefe de Auditoría Operativa, Gerente de Auditoría Interna y Administrador de TI, cada uno con su menú y sus permisos.

## Capturas

| Inicio de sesión | Panel de auditoría |
| --- | --- |
| ![Inicio de sesión](docs/capturas/login.jpg) | ![Panel](docs/capturas/panel.jpg) |

| Reportes | Gestión de usuarios |
| --- | --- |
| ![Reportes](docs/capturas/reportes.jpg) | ![Usuarios](docs/capturas/usuarios.jpg) |

## Tecnologías

- ASP.NET Core MVC 8 (C#, Razor) con Bootstrap 5
- SQL Server y Entity Framework Core 8
- ML.NET 5 para la clasificación de tareas
- PdfPig para leer documentos PDF
- Autenticación con cookies y control de acceso por roles

## Requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server 2019 o superior (Express sirve) y SQL Server Management Studio
- Visual Studio 2022 o Visual Studio Code con C# Dev Kit

## Instalación

1. Clona el repositorio:
   ```bash
   git clone https://github.com/dleiva404/ADP-proyecto.git
   cd ADP-proyecto
   ```
2. Crea la base de datos: abre `Datos/smartprocess_ai.sql` en SQL Server Management Studio y ejecútalo. El script crea la base `smartprocess_ai` con sus tablas, roles, áreas y usuarios iniciales. **Advertencia:** si la base ya existe, el script la borra y la vuelve a crear.
3. Revisa la cadena de conexión en `appsettings.json` (`ConnectionStrings:DefaultConnection`). Si tu instancia tiene nombre, por ejemplo `localhost\SQLEXPRESS`, cámbiala en tu copia local sin subir ese cambio.
4. Ejecuta el proyecto:
   ```bash
   dotnet run
   ```
5. Abre en el navegador la dirección que muestra la consola (por ejemplo `http://localhost:5120`) e inicia sesión con una de las cuentas iniciales del script. Cambia sus contraseñas antes de usar el sistema con datos reales.

## Estructura

| Carpeta | Contenido |
| --- | --- |
| `Controllers/` | Controladores MVC: panel, hallazgos, documentos, correcciones, reportes, usuarios y login |
| `Services/` | Lógica de negocio: flujo de aprobación, motor de reglas, análisis de archivos, ML.NET y reportes |
| `Models/` | Entidades, ViewModels, constantes de roles y estados, y la clase `Formato` |
| `Datos/` | `AppDbContext`, script SQL y datos de entrenamiento del modelo |
| `Views/` | Vistas Razor y la plantilla común `_Layout.cshtml` |
| `wwwroot/` | Estilos (`css/site.css`), scripts y librerías del cliente |

## Equipo

- Carlos Alberto Cornejo Calderón
- David Antonio Leiva Martínez
- Fernando Antonio López Paz
- José David Carabantes Hernández
- Moisés David García Casco

Docente: Evelin Roxana Nájera de Marroquín

## Licencia

Este proyecto se distribuye bajo la licencia **Creative Commons Atribución-NoComercial 4.0 Internacional (CC BY-NC 4.0)**. Puedes copiarlo, adaptarlo y compartirlo citando a sus autores y sin fines comerciales. Consulta el archivo [LICENSE](LICENSE).

[![CC BY-NC 4.0](https://licensebuttons.net/l/by-nc/4.0/88x31.png)](https://creativecommons.org/licenses/by-nc/4.0/deed.es)
