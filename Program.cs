using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Microfinance.Api.Data;
using Microfinance.Api.Models;
using Microfinance.Api.Services;

var builder = WebApplication.CreateBuilder(args);
var jwtKey = builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT key missing");

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement { [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>() });
});
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"], ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), ClockSkew = TimeSpan.FromMinutes(1)
    };
});
builder.Services.AddAuthorization();
builder.Services.AddScoped<FormGuard>();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("index.html");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
    await MemberAdmissionSchema.DeployAsync(db);
    await BranchSchema.DeployAsync(db);
    await MenuSchema.DeployAsync(db);
    await AccessControlSchema.DeployAsync(db);
    await SystemProfileSchema.DeployAsync(db);
    if (!await db.Roles.AnyAsync())
    {
        var adminRole = new AppRole { Name = "Admin", Description = "Full system access" };
        var managerRole = new AppRole { Name = "BranchManager", Description = "Branch-level operational access" };
        db.Roles.AddRange(adminRole, managerRole); await db.SaveChangesAsync();
        db.Users.Add(new AppUser { UserName = "admin", FullName = "System Administrator", PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"), RoleId = adminRole.Id });
        await db.SaveChangesAsync();
    }
    if (!await db.FormDefinitions.AnyAsync())
    {
        db.FormDefinitions.AddRange(
            new FormDefinition { FormCode = FormCodes.Branch, FormName = "Branch Setup", ModuleName = "Organization" },
            new FormDefinition { FormCode = FormCodes.AreaSurvey, FormName = "Area Survey", ModuleName = "Operations" },
            new FormDefinition { FormCode = FormCodes.Samity, FormName = "Centre/Samity Setup", ModuleName = "Operations" },
            new FormDefinition { FormCode = FormCodes.SmallGroup, FormName = "Small Group Setup", ModuleName = "Operations" },
            new FormDefinition { FormCode = FormCodes.MemberAdmission, FormName = "Member Admission", ModuleName = "Member" },
            new FormDefinition { FormCode = FormCodes.MemberKyc, FormName = "Member KYC", ModuleName = "Member" },
            new FormDefinition { FormCode = FormCodes.LoanProduct, FormName = "Loan Product", ModuleName = "Loan" },
            new FormDefinition { FormCode = FormCodes.LoanApplication, FormName = "Loan Application", ModuleName = "Loan" },
            new FormDefinition { FormCode = FormCodes.LoanSchedule, FormName = "Loan Installment Schedule", ModuleName = "Loan" },
            new FormDefinition { FormCode = FormCodes.SavingsProduct, FormName = "Savings Product", ModuleName = "Savings" },
            new FormDefinition { FormCode = FormCodes.SavingsAccount, FormName = "Savings Account Opening", ModuleName = "Savings" },
            new FormDefinition { FormCode = FormCodes.SavingsDeposit, FormName = "Savings Deposit", ModuleName = "Savings" },
            new FormDefinition { FormCode = FormCodes.SavingsWithdrawal, FormName = "Savings Withdrawal", ModuleName = "Savings" },
            new FormDefinition { FormCode = FormCodes.ChartOfAccounts, FormName = "Chart of Accounts", ModuleName = "Accounting" });
        await db.SaveChangesAsync();
    }
    var requiredForms = new[]
    {
        (FormCodes.LoanSchedule, "Loan Installment Schedule", "Loan"),
        (FormCodes.SavingsProduct, "Savings Product", "Savings"),
        (FormCodes.SavingsAccount, "Savings Account Opening", "Savings"),
        (FormCodes.SavingsDeposit, "Savings Deposit", "Savings"),
        (FormCodes.SavingsWithdrawal, "Savings Withdrawal", "Savings")
    };
    foreach (var f in requiredForms)
        if (!await db.FormDefinitions.AnyAsync(x => x.FormCode == f.Item1))
            db.FormDefinitions.Add(new FormDefinition { FormCode = f.Item1, FormName = f.Item2, ModuleName = f.Item3 });
    await db.SaveChangesAsync();
}
app.Run();
