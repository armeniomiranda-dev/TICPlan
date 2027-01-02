using Microsoft.AspNetCore.Mvc;

namespace AppTIC.Web.Controllers;

/// <summary>Documentação da API para os operadores (qualquer utilizador com sessão). O Admin vê-a também na página API.</summary>
public class ApiDocumentacaoController : Controller
{
    public IActionResult Index() => View();
}
