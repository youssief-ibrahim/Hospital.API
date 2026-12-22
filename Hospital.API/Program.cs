using System.Globalization;
using System.Threading.RateLimiting;
using System.Text;
using System.Threading.Tasks;
using Castle.Core.Smtp;
using Hospital.API.Filtter;
using Hospital.API.Middlewares;
using Hospital.Core.Basic;
using Hospital.Core.Helper;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Hospital.EF.Data;
using Hospital.EF.Localization;
using Hospital.EF.Reposatory;
using Hospital.EF.Seeds;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

namespace Hospital.API
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            ConfigureServices(builder);
            var app = builder.Build();


            using (var scope = app.Services.CreateScope())
            {
                var services = scope.ServiceProvider;
                var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
                var rolemanger = services.GetRequiredService<RoleManager<ApplicationRole>>();

                var adminRole = await rolemanger.FindByNameAsync("Admin");
                var initializePermissions = adminRole == null ||
                    !(await rolemanger.GetClaimsAsync(adminRole)).Any(c => c.Type == "Permission");
                await DefaultRoles.SeedAsync(rolemanger);
                await DefultUser.GenerateAdmin(userManager, rolemanger);
                if (initializePermissions) await DefultUser.SeedAdminAllPermissions(rolemanger);
            }

            ConfigurePipeline(app);
            app.Run();
        }

        private const string MyAllowSpecificOrigins = "_myAllowSpecificOrigins";

        public static void ConfigureServices(WebApplicationBuilder builder)
        {
            builder.Services.AddControllers();

            builder.Services.AddCors(options =>
            {
                options.AddPolicy(name: MyAllowSpecificOrigins,
                                  policy =>
                                  {
                                      var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
                                      if (origins?.Length > 0) policy.WithOrigins(origins);
                                      else policy.AllowAnyOrigin();
                                      policy.AllowAnyMethod();
                                      policy.AllowAnyHeader();
                                  });
            });
            var connect = builder.Configuration.GetConnectionString("defultconnection");
            builder.Services.AddDbContext<ApplicationDbContext>(options =>
            //options.UseLazyLoadingProxies().UseSqlServer(connect)); //using  lazyloding
            options.UseSqlServer(connect));
            // without lazyloding
            builder.Services.AddIdentity<ApplicationUser, ApplicationRole>(option =>
            {
                option.SignIn.RequireConfirmedEmail = true;
                option.User.RequireUniqueEmail = true;
            }).AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();

            builder.Services.AddScoped<IEmailService, EmailSender>();

            builder.Services.AddScoped<ITokenReposatory, TokenReposatory>();

            builder.Services.AddAutoMapper(typeof(HelperMapper).Assembly);

            builder.Services.AddScoped(typeof(IGenericReposatory<>), typeof(GenericReposatory<>));

            builder.Services.AddScoped<ResponseHandler>();
            builder.Services.AddScoped<BusinessTransactionFilter>();

            builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermetionPolicyProvider>();

            builder.Services.AddScoped<IAuthorizationHandler, PermetionAuthrizationHandelar>();

            builder.Services.Configure<SecurityStampValidatorOptions>(option =>
            option.ValidationInterval = TimeSpan.Zero
           );

            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy("accounts", context => RateLimitPartition.GetFixedWindowLimiter(
                    (context.Connection.RemoteIpAddress, context.GetEndpoint()?.DisplayName),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1)
                    }));
            });

            builder.Services.AddEndpointsApiExplorer();


            builder.Services.AddAuthentication(option =>
            {
                option.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                option.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                option.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;

            }).AddJwtBearer(option => // vervifed
            {
                option.Events = new JwtBearerEvents { OnTokenValidated = ValidateSession.CheckAsync };
                option.RequireHttpsMetadata = true;
                option.SaveToken = true;  // still token is valied
                option.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateLifetime = true,
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["JWT:SigningKey"] ?? throw new InvalidOperationException("Missing JWT signing key"))),
                    ValidateIssuer = true,
                    ValidIssuer = builder.Configuration["JWT:ValidIssuerIP"],
                    ValidateAudience = true,
                    ValidAudience = builder.Configuration["JWT:ValidAudienceIP"],
                    ClockSkew = TimeSpan.Zero
                };
            });

            #region Authcation in Swagger

            builder.Services.AddSwaggerGen(swagger =>
            {
                //This is to generate the Default UI of Swagger Documentation
                swagger.SwaggerDoc("v1", new OpenApiInfo
                {
                    Version = "v1",
                    Title = "Hospital System API",
                    Description = "Api for Hospital"
                });
                swagger.EnableAnnotations();
                // To Enable authorization using Swagger (JWT)
                swagger.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme()
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.ApiKey,
                    Scheme = "Bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Enter 'Bearer' [space] and then your valid token in the tex"
                });

                swagger.AddSecurityRequirement(new OpenApiSecurityRequirement
                 {
                     {
                        new OpenApiSecurityScheme
                        {
                            Reference = new OpenApiReference
                             {
                                  Type = ReferenceType.SecurityScheme,
                                  Id = "Bearer"
                            }
                         },
                         new string[] {}
                     }
                });
            });
            #endregion
            builder.Services.AddLocalization();

            builder.Services.AddSingleton<IStringLocalizerFactory, JsonStringLocalizerFactory>();

            builder.Services.AddMvc().AddDataAnnotationsLocalization(option =>
              option.DataAnnotationLocalizerProvider = (type, factory) =>
              {
                  return factory.Create(typeof(JsonStringLocalizer));
              }
             );

            builder.Services.Configure<RequestLocalizationOptions>(options =>
            {
                var SupportedCulter = new CultureInfo[]
                {
                   new CultureInfo("en-US"),
                   new CultureInfo("fr-FR"),
                   new CultureInfo("ar-EG"),
                };
                //options.DefaultRequestCulture = new RequestCulture(culture: SupportedCulter[0]); // Optional: Set default culture
                options.SupportedCultures = SupportedCulter;
                //options.SupportedUICultures = SupportedCulter;

            });
        }

        public static void ConfigurePipeline(WebApplication app)
        {
            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            var supportedCulter = new[] { "en-US", "fr-FR", "ar-EG" };
            var requestLocalizationOptions = new RequestLocalizationOptions()
                //.SetDefaultCulture(supportedCulter[0]) // Optional: Set default culture
                .AddSupportedCultures(supportedCulter);

            app.UseRequestLocalization(requestLocalizationOptions);
            app.UseRequestLanguesMidelware(); //custom midelware for set culture from cookie or browser

            app.UseHttpsRedirection();

            app.UseRouting();
            app.UseCors(MyAllowSpecificOrigins);
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();
        }
    }
}
