#include <atomic>
#include <Windows.h>
#include "winrt.hpp"
#include "dynamicloader.hpp"
#include "taskbar/taskbarattributeworker.hpp"
#include "../ProgramLog/log.hpp"

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace {
	constexpr UINT RefreshMessage = WM_APP + 1;
	std::atomic<DWORD> WorkerThread;
}

extern "C" __declspec(dllexport) HRESULT WINAPI RunTaskbar(TaskbarAttributeWorker::theme_callback themeChanged, TaskbarAttributeWorker::status_callback reportStatus) noexcept
{
	if (!themeChanged)
		return E_INVALIDARG;

	try
	{
		winrt::init_apartment(winrt::apartment_type::single_threaded);
		const auto apartment = wil::scope_exit([] { winrt::uninit_apartment(); });
		MSG message;
		PeekMessage(&message, nullptr, 0, 0, PM_NOREMOVE);
		WorkerThread = GetCurrentThreadId();
		const auto workerRegistration = wil::scope_exit([] { WorkerThread = 0; });

		if (reportStatus)
			reportStatus(L"Native STA and message queue created", S_OK);
		Log::Initialize(std::nullopt);
		Config config;
		config.DesktopAppearance.Accent = ACCENT_ENABLE_BLURBEHIND;
		config.DesktopAppearance.ShowLine = true;
		config.MaximisedWindowAppearance.Accent = ACCENT_NORMAL;
		config.CopyDlls = false;
		ConfigManager settings(std::move(config));
		DynamicLoader loader;
		TaskbarAttributeWorker worker(settings, reinterpret_cast<HINSTANCE>(&__ImageBase), loader, std::nullopt, themeChanged, reportStatus);
		if (reportStatus)
			reportStatus(L"Native message loop started", S_OK);

		for (;;)
		{
			const auto result = MsgWaitForMultipleObjectsEx(0, nullptr, INFINITE, QS_ALLINPUT, MWMO_ALERTABLE | MWMO_INPUTAVAILABLE);
			if (result == WAIT_IO_COMPLETION)
				continue;
			if (result != WAIT_OBJECT_0)
				return HRESULT_FROM_WIN32(GetLastError());

			while (PeekMessage(&message, nullptr, 0, 0, PM_REMOVE))
			{
				if (message.message == WM_QUIT)
					return S_OK;
				if (!message.hwnd && message.message == RefreshMessage)
				{
					if (reportStatus)
						reportStatus(L"Refresh is being handled by the native thread", S_OK);
					worker.ResetState(true);
					continue;
				}
				TranslateMessage(&message);
				DispatchMessage(&message);
			}
		}
	}
	catch (...)
	{
		return winrt::to_hresult();
	}
}

extern "C" __declspec(dllexport) BOOL WINAPI RequestTaskbarRefresh() noexcept
{
	const auto thread = WorkerThread.load();
	return thread && PostThreadMessage(thread, RefreshMessage, 0, 0);
}

extern "C" __declspec(dllexport) BOOL WINAPI StopTaskbar() noexcept
{
	const auto thread = WorkerThread.load();
	return thread && PostThreadMessage(thread, WM_QUIT, 0, 0);
}
