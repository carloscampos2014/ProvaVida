using System.Runtime.CompilerServices;

// Testes unitários acessam detalhes internos (ex.: máscara de destino do
// canal de e-mail da Fase 7) sem alargar a API pública.
[assembly: InternalsVisibleTo("ProvaVida.Api.Tests")]
