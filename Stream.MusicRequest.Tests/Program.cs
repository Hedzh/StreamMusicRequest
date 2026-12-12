using Stream.MusicRequest.Tests;

var cases = new List<TestCase>();

cases.AddRange(MoneyTests.All());
cases.AddRange(YandexUrlTests.All());
cases.AddRange(PresentationTests.All());
cases.AddRange(QueueAndRequestTests.All());
cases.AddRange(HttpAndLogTests.All());
cases.AddRange(SettingsTests.All());
cases.AddRange(StorageTests.All());

Console.WriteLine("Stream Music Request 1.4.2 — автоматические тесты");
Console.WriteLine($"Тестов зарегистрировано: {cases.Count}");
Console.WriteLine();

return TestRunner.Run(cases);
