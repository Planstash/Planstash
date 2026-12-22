using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class AnswerCommand(IQuestionService questions) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var id, var text, .. var options]) return Task.FromResult(2);
        if (!CommandOptions.Only(options, ["--question"], [])) return Task.FromResult(2);
        var number = CommandOptions.Value(options, "--question");
        long? questionId = null;
        if (number is not null)
        {
            if (!long.TryParse(number, out var parsed)) return Task.FromResult(2);
            questionId = parsed;
        }
        var answered = questions.Answer(id, text, questionId, "user");
        Console.WriteLine($"{id} answered question {answered.Id}");
        return Task.FromResult(0);
    }
}
