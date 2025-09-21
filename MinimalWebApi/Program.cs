using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using nienull_MinimalWebApi.Data;
using nienull_MinimalWebApi.Models;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using static System.Runtime.InteropServices.JavaScript.JSType;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
  options.UseSqlServer(connectionString));

var connectionStringToDo = builder.Configuration.GetConnectionString("TodoConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<TodoContext>(options =>
  options.UseSqlServer(connectionStringToDo));

builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddIdentityCore<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = false)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opts =>
    {
        opts.MapInboundClaims = false;
        opts.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero, // optional: be strict on expiry
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)
        ),
            NameClaimType = JwtRegisteredClaimNames.Name,
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(policy =>
{
    policy.AddPolicy("CorsPolicy", opt => opt
    .AllowAnyOrigin()
    .AllowAnyHeader()
    .AllowAnyMethod());
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseCors("CorsPolicy");
app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/register", async ([FromBody] nienull_MinimalWebApi.Models.UserInfo model, UserManager<IdentityUser> userManager) =>
{
    var user = new IdentityUser { UserName = model.Email, Email = model.Email };
    var result = await userManager.CreateAsync(user, model.Password);
    if (result.Succeeded)
        return Results.Ok(new { Result = "User created successfully" });

    return Results.BadRequest(result.Errors);
});

app.MapPost("/login", async ([FromBody] nienull_MinimalWebApi.Models.UserInfo model, UserManager<IdentityUser> userManager) =>
{
    var user = await userManager.FindByEmailAsync(model.Email);
    if (user != null && await userManager.CheckPasswordAsync(user, model.Password))
    {
        var token = await GenerateJwtToken(user, userManager);
        return Results.Ok(new { Token = token });
    }
    return Results.Unauthorized();
});

async Task<string> GenerateJwtToken(IdentityUser user, UserManager<IdentityUser> userManager)
{
    var roles = await userManager.GetRolesAsync(user);

    var claims = new List<Claim>
    {
        new Claim(JwtRegisteredClaimNames.Name, user.UserName ?? user.Email ?? user.Id),
        new Claim(JwtRegisteredClaimNames.Sub, user.UserName),
        new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
    };

    claims.AddRange(roles.Select(r => new Claim("role", r)));

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!));
    var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
    issuer: builder.Configuration["Jwt:Issuer"],
    audience: builder.Configuration["Jwt:Audience"],
    claims: claims,
    expires: DateTime.UtcNow.AddMinutes(30),
    signingCredentials: creds);

    return new JwtSecurityTokenHandler().WriteToken(token);
}

app.MapPost("/encryptor", (string[] data, TodoContext todoContext) =>
{
    string dataToEncrypt = data[0];
    string publicKey = data[1];
    string logInUserName = data[2];

    using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
    {
        string base64Key = publicKey
            .Replace("-----BEGIN PUBLIC KEY-----", "")
            .Replace("-----END PUBLIC KEY-----", "")
            .Replace("\n", "").Replace("\r", "").Trim();

        byte[] publicKeyBytes = Convert.FromBase64String(base64Key);
        rsa.ImportSubjectPublicKeyInfo(publicKeyBytes, out _);

        byte[] byteArrayTextToEncrypt = System.Text.Encoding.UTF8.GetBytes(dataToEncrypt);
        byte[] encryptedDataAsByteArray = rsa.Encrypt(byteArrayTextToEncrypt, true);
        var encryptedDataAsString = Convert.ToBase64String(encryptedDataAsByteArray);

        // ---------------------------------------------------------------------------------
        // Save to database
        var logInUserId = todoContext.Cprs.FirstOrDefault(x => x.User == logInUserName).Id;

        var todo = new nienull_MinimalWebApi.Models.Todolist
        {
            UserId = logInUserId,
            Item = encryptedDataAsString
        };

        todoContext.Todolists.Add(todo);
        todoContext.SaveChanges();
        // ---------------------------------------------------------------------------------

        return Results.Ok();
    }
}).RequireAuthorization();

app.Run();
