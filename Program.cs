using Microsoft.EntityFrameworkCore;
using StajYönetimSistemi.Data;
using StajYönetimSistemi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=StajDb;Trusted_Connection=True;MultipleActiveResultSets=true",
        sqlServerOptions => sqlServerOptions.EnableRetryOnFailure()
    ));

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(4);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Ekip Servisleri + SQL SaklÄ± Yordam KÃ¶prÃ¼sÃ¼
builder.Services.AddScoped<IDosyaDepolamaServisi, YerelDosyaDepolamaServisi>();
builder.Services.AddScoped<IOcrServisi, Ek16OcrServisi>();
builder.Services.AddSingleton<OcrArkaPlanServisi>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<OcrArkaPlanServisi>());
builder.Services.AddHttpClient<GoogleFormServisi>();
builder.Services.AddScoped<Ek17UretimServisi>();
builder.Services.AddScoped<StajVeritabaniServisi>();
builder.Services.AddScoped<OcrRaporServisi>();
builder.Services.AddScoped<BildirimServisi>();
builder.Services.AddScoped<Ek17BelgeServisi>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseSession();
app.UseAuthorization();

app.UseStaticFiles();
app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auth}/{action=Login}/{id?}");

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    dbContext.Database.Migrate();
}

app.Run();
