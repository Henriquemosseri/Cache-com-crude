using Dapper;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using Newtonsoft.Json;
using performance_cache.Model;
using StackExchange.Redis;

namespace performance_cache.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class VehicleController : ControllerBase
    {
        private const string key = "get-vehicles"; // Alterei o nome da chave para refletir os veículos
        private const string redisConnection = "localhost:6379";
        private const string connectionString = "Server=localhost;database=fiap;User=root;Password=123";

        [HttpGet]
        public async Task<IActionResult> Get()
        {
            // Implementar o cachê 
            var redis = ConnectionMultiplexer.Connect(redisConnection);
            IDatabase db = redis.GetDatabase();
            await db.KeyExpireAsync(key, TimeSpan.FromMinutes(20));
            string vehicleValue = await db.StringGetAsync(key);

            if (!string.IsNullOrEmpty(vehicleValue))
            {
                return Ok(vehicleValue);
            }

            // Buscando no banco
            using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync();
            string sql = "select id, brand, model, year, plate from vehicles;"; // Alterei o nome da tabela para 'vehicles'
            var vehicles = await connection.QueryAsync<Vehicle>(sql); // Modifiquei para usar a classe Vehicle
            var vehiclesJson = JsonConvert.SerializeObject(vehicles);
            await db.StringSetAsync(key, vehiclesJson); // Configura o cachê

            Thread.Sleep(3000); // Forçando uma espera 
            return Ok(vehicles);
        }

        [HttpPost]
        public async Task<IActionResult> Post([FromBody] Vehicle vehicle) // Modifiquei para usar a classe Vehicle
        {
            if (vehicle == null)
                return BadRequest("Dados inválidos");

            using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync();

            string sql = @"
                insert into vehicles(brand, model, year, plate) 
                values(@Brand, @Model, @Year, @Plate); 
                select last_insert_id();
            ";

            var newId = await connection.QuerySingleAsync<int>(sql, vehicle);
            vehicle.Id = newId;

            // Invalidar o cachê
            await InvalidateCache();

            return CreatedAtAction(nameof(Get), new { id = newId }, vehicle);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Put(int id, [FromBody] Vehicle vehicle) // Modifiquei para usar a classe Vehicle
        {
            if (vehicle == null || vehicle.Id != id)
                return BadRequest("Veículo inválido");

            string sql = @"
                    update vehicles set
                    brand = @Brand,
                    model = @Model,
                    year = @Year,
                    plate = @Plate
                    where id = @Id;
             ";

            using var connection = new MySqlConnection(connectionString);
            var rowsAffected = await connection.ExecuteAsync(sql, vehicle);
            if (rowsAffected == 0)
                return NotFound("Nenhum veículo encontrado!");

            await InvalidateCache();
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            if (id == 0)
                return BadRequest("Identificador não informado");

            using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync();
            string sql = "delete from vehicles where id = @id"; // Alterei o nome da tabela para 'vehicles'
            var rowsAffected = await connection.ExecuteAsync(sql, new { id });
            await InvalidateCache();
            return NoContent();
        }

        private async Task InvalidateCache()
        {
            var redis = ConnectionMultiplexer.Connect(redisConnection);
            IDatabase db = redis.GetDatabase();
            await db.KeyDeleteAsync(key);
        }
    }
}
