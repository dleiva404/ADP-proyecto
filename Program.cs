using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<SmartProcessAI.Services.MotorReglasService>();
builder.Services.AddSingleton<SmartProcessAI.Services.AnalisisMLService>();
builder.Services.AddScoped<SmartProcessAI.Services.AnalizadorTareaService>();
builder.Services.AddScoped<SmartProcessAI.Services.UsuarioService>();
builder.Services.AddScoped<SmartProcessAI.Services.DocumentoService>();
builder.Services.AddScoped<SmartProcessAI.Services.RevisorReglasService>();
builder.Services.AddSingleton<SmartProcessAI.Services.AnalizadoresFormato>();
builder.Services.AddScoped<SmartProcessAI.Services.ArchivoAnalisisService>();
builder.Services.AddScoped<SmartProcessAI.Services.CorreccionService>();
builder.Services.AddScoped<SmartProcessAI.Services.ReporteService>();

builder.Services.AddDbContext<SmartProcessAI.Datos.AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login";
        options.AccessDeniedPath = "/panel";
    });

var app = builder.Build();
var ml = app.Services.GetRequiredService<SmartProcessAI.Services.AnalisisMLService>();
ml.EntrenarModelos(Path.Combine(app.Environment.ContentRootPath, "Datos", "tareas_ejemplo.csv"));
ml.EntrenarModeloTipoProblema(Path.Combine(app.Environment.ContentRootPath, "Datos", "tareas_por_area.csv"));

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Login}/{action=Index}/{id?}");

app.Run();
