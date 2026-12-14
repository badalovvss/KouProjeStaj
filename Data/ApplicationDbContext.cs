using Microsoft.EntityFrameworkCore;
using StajYönetimSistemi.Models;

namespace StajYönetimSistemi.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

                protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Evrak>().ToTable("Evraklar", t => t.UseSqlOutputClause(false));
        }

        public DbSet<Kullanici> Kullanicilar { get; set; }
        public DbSet<Ogrenci> Ogrenciler { get; set; }
        public DbSet<Admin> Adminler { get; set; }
        public DbSet<Evrak> Evraklar { get; set; }
    }
}