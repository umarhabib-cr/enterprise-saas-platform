using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
namespace EnterpriseSaaS.Api.Services;
public sealed record RegisterRequest(string TenantName,string FullName,string Email,string Password);
public sealed record LoginRequest(string Email,string Password);
public sealed record AuthResponse(string AccessToken,DateTimeOffset ExpiresAt,string Email,string FullName,string Role,Guid TenantId);
public sealed class AuthService(AppDbContext db,IConfiguration config) {
 private readonly PasswordHasher<User> hasher=new();
 public async Task<AuthResponse?> RegisterAsync(RegisterRequest request,CancellationToken ct) { var email=request.Email.Trim().ToLowerInvariant(); if(await db.Users.AnyAsync(x=>x.Email==email,ct)) return null; var tenant=new Tenant{Name=request.TenantName.Trim()}; var user=new User{Tenant=tenant,Email=email,FullName=request.FullName.Trim(),Role="Owner"}; user.PasswordHash=hasher.HashPassword(user,request.Password); db.Tenants.Add(tenant); db.Users.Add(user); await db.SaveChangesAsync(ct); return Token(user); }
 public async Task<AuthResponse?> LoginAsync(LoginRequest request,CancellationToken ct) { var email=request.Email.Trim().ToLowerInvariant(); var user=await db.Users.SingleOrDefaultAsync(x=>x.Email==email,ct); if(user is null) return null; return hasher.VerifyHashedPassword(user,user.PasswordHash,request.Password)==PasswordVerificationResult.Failed?null:Token(user); }
 private AuthResponse Token(User user) { var key=config["JWT_SIGNING_KEY"]??config["Jwt:SigningKey"]??throw new InvalidOperationException("JWT signing key is not configured."); var issuer=config["JWT_ISSUER"]??"EnterpriseSaaS"; var audience=config["JWT_AUDIENCE"]??"EnterpriseSaaS.Web"; var expires=DateTimeOffset.UtcNow.AddHours(1); var claims=new[]{new Claim(JwtRegisteredClaimNames.Sub,user.Id.ToString()),new Claim(JwtRegisteredClaimNames.Email,user.Email),new Claim(ClaimTypes.Name,user.FullName),new Claim(ClaimTypes.Role,user.Role),new Claim("tenant_id",user.TenantId.ToString()),new Claim("role",user.Role)}; var creds=new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256); var jwt=new JwtSecurityToken(issuer,audience,claims,expires:expires.UtcDateTime,signingCredentials:creds); return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(jwt),expires,user.Email,user.FullName,user.Role,user.TenantId); }
}
