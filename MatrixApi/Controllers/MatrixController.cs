using Microsoft.AspNetCore.Mvc;

namespace MatrixApi.Controllers
{
    [ApiController]
    [Route("api/v1/matrix")]
    public class MatrixController : ControllerBase
    {
        [HttpPost("diagonals")]
        public IActionResult CalculateDiagonals([FromBody] MatrixRequest request)
        {
            var matrix = request.Matrix;

            // Негативный сценарий 1: Пустая матрица
            if (matrix == null || matrix.Length == 0)
            {
                return BadRequest(new { detail = "Матрица не может быть пустой." });
            }

            int n = matrix.Length;

            // Негативный сценарий 2: Проверка на квадратность и наличие null-строк
            foreach (var row in matrix)
            {
                if (row == null || row.Length != n)
                {
                    return BadRequest(new { detail = "Матрица должна быть квадратной (количество строк равно количеству столбцов)." });
                }
            }

            double mainDiagonalSum = 0;
            double secondaryDiagonalSum = 0;

            // Вычисление сумм диагоналей
            for (int i = 0; i < n; i++)
            {
                mainDiagonalSum += matrix[i][i];
                secondaryDiagonalSum += matrix[i][n - 1 - i];
            }

            double totalSum = mainDiagonalSum + secondaryDiagonalSum;

            // Если размер матрицы нечетный, центральный элемент мы посчитали дважды.
            // Вычитаем его один раз.
            if (n % 2 != 0)
            {
                int centerIndex = n / 2;
                totalSum -= matrix[centerIndex][centerIndex];
            }

            return Ok(new MatrixResponse
            {
                Message = $"Сумма элементов на диагоналях: {totalSum}",
                Sum = totalSum
            });
        }
    }

    // Модель входных данных
    public class MatrixRequest
    {
        public double[][] Matrix { get; set; }
    }

    // Модель ответа
    public class MatrixResponse
    {
        public string Message { get; set; }
        public double Sum { get; set; }
    }
}