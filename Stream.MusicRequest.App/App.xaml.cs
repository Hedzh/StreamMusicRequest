using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Stream.MusicRequest.Core.Diagnostics;
using Stream.MusicRequest.Core.Infrastructure.Storage;

namespace Stream.MusicRequest.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName =
        @"Local\StreamMusicRequest.SingleInstance";

    private Mutex? _singleInstanceMutex;
    private bool _ownsSingleInstanceMutex;

    protected override void OnStartup(
        StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException +=
            OnDispatcherUnhandledException;

        AppDomain.CurrentDomain.UnhandledException +=
            OnDomainUnhandledException;

        TaskScheduler.UnobservedTaskException +=
            OnUnobservedTaskException;

        string storageRoot;

        try
        {
            storageRoot =
                StoragePaths.RootDirectory;
        }
        catch (Exception exception)
        {
            AppMessageBox.Show(
                "Не удалось определить доступную папку данных SMR.\n\n" +
                $"Причина: {exception.Message}",
                "Ошибка хранилища SMR",
                MessageBoxButton.OK,
                MessageBoxImage.Error,
                topmost: true);

            Shutdown(1);
            return;
        }

        FileLogger.Info(
            $"Используется каталог данных SMR: {storageRoot}");

        if (!TryAcquireSingleInstance())
        {
            FileLogger.Info(
                "Запуск отменён: уже работает другой экземпляр SMR.");

            AppMessageBox.Show(
                "Stream Music Request уже запущен.\n\n" +
                "Закройте работающее окно приложения и попробуйте снова.",
                "SMR уже запущен",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            Shutdown(0);
            return;
        }

        try
        {
            var window =
                new MainWindow();

            MainWindow = window;
            window.Show();
        }
        catch (LocalServerStartupException ex)
        {
            FileLogger.Error(
                "Не удалось запустить локальные сервисы SMR.",
                ex);

            AppMessageBox.Show(
                ex.Message,
                "Не удалось запустить SMR",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(1);
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Критическая ошибка при запуске SMR.",
                ex);

            AppMessageBox.Show(
                $"Не удалось запустить SMR.\n\n{ex.Message}",
                "Ошибка запуска",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(1);
        }
    }

    protected override void OnExit(
        ExitEventArgs e)
    {
        DispatcherUnhandledException -=
            OnDispatcherUnhandledException;

        AppDomain.CurrentDomain.UnhandledException -=
            OnDomainUnhandledException;

        TaskScheduler.UnobservedTaskException -=
            OnUnobservedTaskException;

        ReleaseSingleInstance();

        base.OnExit(e);
    }

    private bool TryAcquireSingleInstance()
    {
        try
        {
            _singleInstanceMutex =
                new Mutex(
                    initiallyOwned: true,
                    SingleInstanceMutexName,
                    out var createdNew);

            _ownsSingleInstanceMutex =
                createdNew;

            if (!createdNew)
            {
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            // Если мьютекс недоступен (ограничения системы), запуск не блокируем:
            // дальнейшая проверка занятых портов всё равно не даст открыть два экземпляра.
            FileLogger.Error(
                "Не удалось проверить единственный экземпляр SMR.",
                ex);

            return true;
        }
    }

    private void ReleaseSingleInstance()
    {
        if (!_ownsSingleInstanceMutex ||
            _singleInstanceMutex == null)
        {
            return;
        }

        try
        {
            _singleInstanceMutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Мьютекс уже освобождён — это не ошибка завершения.
        }
        finally
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            _ownsSingleInstanceMutex = false;
        }
    }

    private void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        FileLogger.Error(
            "Необработанное исключение в UI-потоке.",
            e.Exception);

        try
        {
            AppMessageBox.Show(
                "Произошла непредвиденная ошибка.\n\n" +
                $"{e.Exception.Message}\n\n" +
                "Приложение будет закрыто. Подробности сохранены в журнале.",
                "Ошибка SMR",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // Если показать сообщение не удалось, продолжаем корректное завершение.
        }

        e.Handled = true;
        Shutdown(1);
    }

    private static void OnDomainUnhandledException(
        object? sender,
        UnhandledExceptionEventArgs e)
    {
        FileLogger.Error(
            "Необработанное исключение вне UI-потока.",
            e.ExceptionObject as Exception);
    }

    private static void OnUnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        FileLogger.Error(
            "Необработанное исключение фоновой задачи.",
            e.Exception);

        e.SetObserved();
    }
}
