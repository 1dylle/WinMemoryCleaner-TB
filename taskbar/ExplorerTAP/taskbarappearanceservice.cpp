#include "taskbarappearanceservice.hpp"
#include <CommCtrl.h>
#include <RpcProxy.h>
#include <shellapi.h>
#include <wil/cppwinrt_helpers.h>
#include <winrt/Windows.Management.Deployment.h>

#include "constants.hpp"
#include "util/color.hpp"

#include "XamlBlurBrush.h"

extern "C"
{
	_Check_return_ HRESULT STDAPICALLTYPE DLLGETCLASSOBJECT_ENTRY(_In_ REFCLSID rclsid, _In_ REFIID riid, _Outptr_ void** ppv);
}

DWORD TaskbarAppearanceService::s_ProxyStubRegistrationCookie = 0;

TaskbarAppearanceService::TaskbarAppearanceService() :
	m_RegisterCookie(0),
	m_XamlThreadQueue(winrt::Windows::System::DispatcherQueue::GetForCurrentThread())
{
	InstallProxyStub();
	winrt::check_hresult(RegisterActiveObject(static_cast<ITaskbarAppearanceService*>(this), CLSID_TaskbarAppearanceService, ACTIVEOBJECT_STRONG, &m_RegisterCookie));
}

HRESULT TaskbarAppearanceService::GetVersion(DWORD* apiVersion) noexcept
{
	if (apiVersion)
	{
		*apiVersion = TAP_API_VERSION;
	}

	return S_OK;
}

HRESULT TaskbarAppearanceService::SetTaskbarAppearance(HWND taskbar, TaskbarBrush brush, UINT color, UINT theme, DWORD* clockStatus) try
{
	*clockStatus = 0;
	if (const auto info = GetTaskbarInfo(taskbar))
	{
		if (info->background.control && info->background.originalFill)
		{
			EnsureSubclass(taskbar);

			const winrt::Windows::UI::Color tint = Util::Color::FromABGR(color);
			wux::Media::Brush newBrush = nullptr;
			if (brush == Acrylic)
			{
				wux::Media::AcrylicBrush acrylicBrush;
				// on the taskbar, using Backdrop instead of HostBackdrop
				// makes the effect still show what's behind, but also not disable itself
				// when the window isn't active
				// this is because it sources what's behind the XAML, and the taskbar window
				// is transparent so what's behind is actually the content behind the window
				// (it doesn't need to poke a hole like HostBackdrop)
				acrylicBrush.BackgroundSource(wux::Media::AcrylicBackgroundSource::Backdrop);
				acrylicBrush.TintColor(tint);

				newBrush = std::move(acrylicBrush);
			}
			else if (brush == SolidColor)
			{
				wux::Media::SolidColorBrush solidBrush;
				solidBrush.Color(tint);

				newBrush = std::move(solidBrush);
			}

			info->style->customBackground = newBrush;
			info->background.control.Fill(newBrush);
		}
		info->style->Apply(static_cast<wux::ElementTheme>(theme));
		*clockStatus = info->style->Status();
	}

	return S_OK;
}
catch (...)
{
	return winrt::to_hresult();
}

HRESULT TaskbarAppearanceService::SetTaskbarBlur(HWND taskbar, UINT color, FLOAT blurAmount, UINT theme, DWORD* clockStatus) try
{
	*clockStatus = 0;
	const auto info = GetTaskbarInfo(taskbar);
	if (theme && (!info || !info->background.control || !info->background.originalFill))
		return E_PENDING;
	if (info)
	{
		if (info->background.control && info->background.originalFill)
		{
			EnsureSubclass(taskbar);

			const winrt::Windows::UI::Color tint = Util::Color::FromABGR(color);
			const wfn::float4 tintHdr = {
				tint.R / 255.0f,
				tint.G / 255.0f,
				tint.B / 255.0f,
				tint.A / 255.0f
			};

			auto compositor = wuxh::ElementCompositionPreview::GetElementVisual(info->background.control).Compositor();
			info->style->customBackground = winrt::make<XamlBlurBrush>(std::move(compositor), blurAmount, tintHdr);
			info->background.control.Fill(info->style->customBackground);
		}
		info->style->Apply(static_cast<wux::ElementTheme>(theme));
		*clockStatus = info->style->Status();
	}

	return S_OK;
}
catch (...)
{
	return winrt::to_hresult();
}

HRESULT TaskbarAppearanceService::ReturnTaskbarToDefaultAppearance(HWND taskbar, UINT theme) try
{
	const auto info = GetTaskbarInfo(taskbar);
	if (theme && (!info || !info->background.control || !info->background.originalFill))
		return E_PENDING;
	if (info)
	{
		RemoveBackgroundSubclass(taskbar);
		info->style->Apply(static_cast<wux::ElementTheme>(theme));
		// Applying a theme can replace the background element.
		const auto current = GetTaskbarInfo(taskbar);
		if (!current || !current->background.control || !current->background.originalFill)
			return E_PENDING;
		RestoreDefaultControlFill(current->background);
		current->style->customBackground = nullptr;
		InvalidateRect(taskbar, nullptr, TRUE);
	}

	return S_OK;
}
catch (...)
{
	return winrt::to_hresult();
}

HRESULT TaskbarAppearanceService::SetTaskbarBorderVisibility(HWND taskbar, BOOL visible) try
{
	if (const auto info = GetTaskbarInfo(taskbar))
	{
		if (visible)
		{
			RestoreDefaultControlFill(info->border);
		}
		else if (info->border.control && info->border.originalFill)
		{
			wux::Media::SolidColorBrush brush;
			brush.Opacity(0);
			info->border.control.Fill(brush);
		}
	}

	return S_OK;
}
catch (...)
{
	return winrt::to_hresult();
}

HRESULT TaskbarAppearanceService::RestoreAllTaskbarsToDefault() try
{
	for (const auto& [handle, info] : m_Taskbars)
	{
		RemoveBackgroundSubclass(GetAncestor(info.window, GA_PARENT));
		RestoreDefaultControlFill(info.background);
		info.style->customBackground = nullptr;
		RestoreDefaultControlFill(info.border);
		info.style->Apply(wux::ElementTheme::Default, false);
	}

	return S_OK;
}
catch (...)
{
	return winrt::to_hresult();
}

HRESULT TaskbarAppearanceService::RestoreAllTaskbarsToDefaultWhenProcessDies(DWORD pid)
{
	if (!m_Process)
	{
		m_Process.reset(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, false, pid));
		if (!m_Process) [[unlikely]]
		{
			return HRESULT_FROM_WIN32(GetLastError());
		}

		if (!RegisterWaitForSingleObject(m_WaitHandle.put(), m_Process.get(), ProcessWaitCallback, this, INFINITE, WT_EXECUTEONLYONCE))
		{
			m_Process.reset();
			return HRESULT_FROM_WIN32(GetLastError());
		}

		return S_OK;
	}
	else
	{
		if (GetProcessId(m_Process.get()) == pid)
		{
			return S_OK; // already watching for this process to die.
		}
		else
		{
			return E_ILLEGAL_METHOD_CALL;
		}
	}
}

HRESULT TaskbarAppearanceService::KillExplorerWhenPackageUninstalls(LPCWSTR packageFullName) try
{
	const std::wstring_view packageFullNameSv { packageFullName };

	if (!m_PackageCatalog)
	{
		winrt::Windows::Management::Deployment::PackageManager pm;
		auto catalog = wam::PackageCatalog::OpenForPackage(pm.FindPackageForUser(L"", packageFullNameSv));

		m_PackageUninstallingToken = catalog.PackageUninstalling({ get_weak(), &TaskbarAppearanceService::OnPackageUninstalling });
		m_PackageUpdatingToken = catalog.PackageUpdating({ get_weak(), &TaskbarAppearanceService::OnPackageUpdating });
		m_PackageBeingWatched = packageFullNameSv;
		m_PackageCatalog = std::move(catalog);

		return S_OK;
	}
	else
	{
		if (m_PackageBeingWatched == packageFullNameSv)
		{
			return S_OK; // already watching for this package to get uninstalled.
		}
		else
		{
			return E_ILLEGAL_METHOD_CALL;
		}
	}
}
catch (...)
{
	return winrt::to_hresult();
}

void TaskbarAppearanceService::RegisterTaskbar(InstanceHandle frameHandle, HWND window, wux::FrameworkElement frame)
{
	const auto it = m_Taskbars.try_emplace(frameHandle, TaskbarInfo { { }, { }, window }).first;
	it->second.style->RegisterElement(frameHandle, frame);
}

void TaskbarAppearanceService::RegisterTrayTheme(InstanceHandle handle, wux::FrameworkElement element, bool overflow)
{
	const auto root = element.XamlRoot();
	for (const auto& [frame, info] : m_Taskbars)
	{
		const auto frameElement = info.style->elements.find(frame);
		if (root && frameElement != info.style->elements.end() && frameElement->second.control.XamlRoot() == root)
		{
			info.style->RegisterElement(handle, element, overflow);
			return;
		}
	}

	// The overflow can have its own XAML island. For the one-monitor trial,
	// there is exactly one taskbar that can own this surface.
	if (m_Taskbars.size() == 1 && GetSystemMetrics(SM_CMONITORS) == 1)
	{
		m_Taskbars.begin()->second.style->RegisterElement(handle, element, overflow);
	}
}

void TaskbarAppearanceService::RegisterTaskbarBackground(InstanceHandle frameHandle, wux::Shapes::Shape element)
{
	if (const auto it = m_Taskbars.find(frameHandle); it != m_Taskbars.end())
	{
		auto& background = it->second.background;
		if (background.control == element)
			return;
		const auto property = wux::Shapes::Shape::FillProperty();
		if (background.control && background.fillChangedToken)
			background.control.UnregisterPropertyChangedCallback(property, background.fillChangedToken);
		background.control = element;
		background.originalFill = element.Fill();
		if (background.originalFill == it->second.style->customBackground)
			background.originalFill = nullptr;
		background.fillChangedToken = element.RegisterPropertyChangedCallback(property, { get_weak(), &TaskbarAppearanceService::OnTaskbarBackgroundUpdated });
	}
}

void TaskbarAppearanceService::RegisterTaskbarBorder(InstanceHandle frameHandle, wux::Shapes::Shape element)
{
	if (const auto it = m_Taskbars.find(frameHandle); it != m_Taskbars.end())
	{
		it->second.border.control = element;

		it->second.border.fillChangedToken = element.RegisterPropertyChangedCallback(wux::Shapes::Shape::FillProperty(), { get_weak(), &TaskbarAppearanceService::OnTaskbarBorderUpdated });
		it->second.border.originalFill = element.Fill();
	}
}

void TaskbarAppearanceService::TaskbarStyle::RegisterElement(InstanceHandle handle, wux::FrameworkElement element, bool overflow)
{
	const auto property = wux::FrameworkElement::RequestedThemeProperty();
	const bool hadLocalValue = element.ReadLocalValue(property) != wux::DependencyProperty::UnsetValue();
	const auto [it, inserted] = elements.try_emplace(handle, ThemeElement { element, element.RequestedTheme(), hadLocalValue, overflow });
	if (inserted && active && ThemeFor(it->second) != wux::ElementTheme::Default)
	{
		const auto target = it->second;
		SetElementTheme(target, ThemeFor(target));
	}
}

wux::ElementTheme TaskbarAppearanceService::TaskbarStyle::ThemeFor(const ThemeElement& element) const noexcept
{
	return active && element.overflow ? wux::ElementTheme::Light : theme;
}

void TaskbarAppearanceService::TaskbarStyle::SetElementTheme(const ThemeElement& element, wux::ElementTheme value)
{
	if (value != wux::ElementTheme::Default)
	{
		if (element.control.RequestedTheme() != value)
		{
			element.control.RequestedTheme(value);
		}
	}
	else if (element.hadLocalValue)
	{
		element.control.RequestedTheme(element.original);
	}
	else
	{
		element.control.ClearValue(wux::FrameworkElement::RequestedThemeProperty());
	}
}

void TaskbarAppearanceService::TaskbarStyle::Apply(wux::ElementTheme value, bool running)
{
	if (theme == value && active == running)
	{
		return;
	}

	theme = value;
	active = running;
	for (auto& [handle, label] : labels)
	{
		Restore(label);
	}
	brush = nullptr;
	// RequestedTheme can recreate XAML elements; do not iterate the changing map.
	const auto snapshot = elements;
	for (const auto& [handle, element] : snapshot)
	{
		if (elements.contains(handle))
		{
			SetElementTheme(element, ThemeFor(element));
		}
	}
	for (auto& [handle, label] : labels)
	{
		Update(label);
	}
}

DWORD TaskbarAppearanceService::TaskbarStyle::Status() const noexcept
{
	DWORD styled = 0;
	for (const auto& [handle, label] : labels)
	{
		styled += label.overridden ? 1 : 0;
	}
	return MAKELONG(static_cast<WORD>(labels.size()), static_cast<WORD>(styled));
}

void TaskbarAppearanceService::TaskbarStyle::Update(ClockText& label)
{
	if (theme == wux::ElementTheme::Default)
	{
		Restore(label);
		return;
	}
	if (label.overridden)
	{
		return;
	}

	const auto property = wux::Controls::TextBlock::ForegroundProperty();
	const auto local = label.control.ReadLocalValue(property);
	// A pre-existing local expression belongs to Explorer. Leave its source intact.
	if (label.control.GetBindingExpression(property) ||
		(local != wux::DependencyProperty::UnsetValue() && !local.try_as<wux::Media::Brush>()))
	{
		return;
	}

	if (!brush)
	{
		const uint8_t shade = theme == wux::ElementTheme::Dark ? 255 : 0;
		brush = wux::Media::SolidColorBrush(winrt::Windows::UI::Color { 255, shade, shade, shade });
	}
	label.control.Foreground(brush);
	label.originalLocalValue = local;
	label.overridden = true;
}

void TaskbarAppearanceService::TaskbarStyle::Restore(ClockText& label)
{
	if (!label.overridden)
	{
		return;
	}

	const auto property = wux::Controls::TextBlock::ForegroundProperty();
	if (label.originalLocalValue == wux::DependencyProperty::UnsetValue())
	{
		label.control.ClearValue(property);
	}
	else
	{
		label.control.SetValue(property, label.originalLocalValue);
	}
	label.overridden = false;
	label.originalLocalValue = nullptr;
}

void TaskbarAppearanceService::RegisterClockText(InstanceHandle frameHandle, InstanceHandle textHandle, wux::Controls::TextBlock element)
{
	auto it = m_Taskbars.find(frameHandle);
	if (it == m_Taskbars.end() && m_Taskbars.size() == 1 && GetSystemMetrics(SM_CMONITORS) == 1)
	{
		// On some taskbars, the tray content is a sibling of the taskbar frame.
		it = m_Taskbars.begin();
	}

	if (it != m_Taskbars.end())
	{
		auto clock = it->second.style;
		if (const auto [label, inserted] = clock->labels.try_emplace(textHandle, ClockText { element }); inserted)
		{
			clock->Update(label->second);
		}
	}
}

void TaskbarAppearanceService::UnregisterClockText(InstanceHandle textHandle)
{
	for (auto& [frame, info] : m_Taskbars)
	{
		if (textHandle != frame)
		{
			info.style->elements.erase(textHandle);
		}
		if (const auto label = info.style->labels.find(textHandle); label != info.style->labels.end())
		{
			TaskbarStyle::Restore(label->second);
			info.style->labels.erase(label);
			return;
		}
	}
}

void TaskbarAppearanceService::UnregisterTaskbar(InstanceHandle frameHandle)
{
	if (auto it = m_Taskbars.find(frameHandle); it != m_Taskbars.end())
	{
		const auto fillProperty = wux::Shapes::Shape::FillProperty();
		if (it->second.background.fillChangedToken != 0)
		{
			it->second.background.control.UnregisterPropertyChangedCallback(fillProperty, it->second.background.fillChangedToken);
		}

		if (it->second.border.fillChangedToken != 0)
		{
			it->second.border.control.UnregisterPropertyChangedCallback(fillProperty, it->second.border.fillChangedToken);
		}

		it->second.style->Apply(wux::ElementTheme::Default, false);
		m_Taskbars.erase(it);
	}
}

TaskbarAppearanceService::~TaskbarAppearanceService()
{
	if (m_PackageCatalog)
	{
		m_PackageCatalog.PackageUpdating(m_PackageUpdatingToken);
		m_PackageCatalog.PackageUninstalling(m_PackageUninstallingToken);

		m_PackageBeingWatched.clear();
		m_PackageUpdatingToken = { };
		m_PackageUninstallingToken = { };
		m_PackageCatalog = nullptr;
	}

	// wait for all callbacks to be done, as they have a raw pointer to the instance.
	winrt::check_bool(UnregisterWaitEx(m_WaitHandle.get(), INVALID_HANDLE_VALUE));
	m_WaitHandle.release();

	m_Process.reset();

	winrt::check_hresult(RestoreAllTaskbarsToDefault());
	winrt::check_hresult(RevokeActiveObject(m_RegisterCookie, nullptr));
}

void TaskbarAppearanceService::InstallProxyStub()
{
	if (!s_ProxyStubRegistrationCookie)
	{
		winrt::com_ptr<IUnknown> proxyStub;
		winrt::check_hresult(DLLGETCLASSOBJECT_ENTRY(PROXY_CLSID_IS, winrt::guid_of<decltype(proxyStub)::type>(), proxyStub.put_void()));
		winrt::check_hresult(CoRegisterClassObject(PROXY_CLSID_IS, proxyStub.get(), CLSCTX_INPROC_SERVER, REGCLS_MULTIPLEUSE, &s_ProxyStubRegistrationCookie));

		winrt::check_hresult(CoRegisterPSClsid(IID_ITaskbarAppearanceService, PROXY_CLSID_IS));
		winrt::check_hresult(CoRegisterPSClsid(IID_IVersionedApi, PROXY_CLSID_IS));
	}
}

void TaskbarAppearanceService::UninstallProxyStub()
{
	if (s_ProxyStubRegistrationCookie)
	{
		winrt::check_hresult(CoRevokeClassObject(s_ProxyStubRegistrationCookie));
	}
}

winrt::fire_and_forget TaskbarAppearanceService::OnProcessDied()
{
	m_WaitHandle.reset();
	m_Process.reset();

	const auto self_weak = get_weak();
	co_await wil::resume_foreground(m_XamlThreadQueue);

	if (const auto self = self_weak.get())
	{
		self->RestoreAllTaskbarsToDefault();
	}
}

void TaskbarAppearanceService::OnPackageUninstalling(const wam::PackageCatalog&, const wam::PackageUninstallingEventArgs &args)
{
	if (args.Package().Id().FullName() == m_PackageBeingWatched)
	{
		// kill explorer to force the system to restart it, thereby unloading our DLL.
		TerminateProcess(GetCurrentProcess(), 0);
	}
}

void TaskbarAppearanceService::OnPackageUpdating(const wam::PackageCatalog&, const wam::PackageUpdatingEventArgs &args)
{
	if (args.SourcePackage().Id().FullName() == m_PackageBeingWatched)
	{
		// kill explorer to force the system to restart it, thereby unloading our DLL.
		TerminateProcess(GetCurrentProcess(), 0);
	}
}

std::optional<TaskbarAppearanceService::TaskbarInfo> TaskbarAppearanceService::GetTaskbarInfo(HWND taskbar) noexcept
{
	for (const auto& [handle, info] : m_Taskbars)
	{
		if (GetAncestor(info.window, GA_PARENT) == taskbar)
		{
			return info;
		}
	}

	return std::nullopt;
}

void TaskbarAppearanceService::OnTaskbarBackgroundUpdated(const wux::DependencyObject &sender, const wux::DependencyProperty&)
{
	for (auto& [handle, info] : m_Taskbars)
	{
		if (sender == info.background.control)
		{
			const auto fill = info.background.control.Fill();
			if (fill && fill != info.style->customBackground)
				info.background.originalFill = fill;
		}
	}
}

void TaskbarAppearanceService::OnTaskbarBorderUpdated(const wux::DependencyObject &sender, const wux::DependencyProperty&)
{
	for (auto& [handle, info] : m_Taskbars)
	{
		if (sender == info.border.control && !info.border.originalFill)
		{
			info.border.originalFill = info.border.control.Fill();
		}
	}
}

void TaskbarAppearanceService::RestoreDefaultControlFill(const ControlInfo<wux::Shapes::Shape> &info)
{
	if (info.control && info.originalFill)
	{
		info.control.Fill(info.originalFill);
	}
}

void TaskbarAppearanceService::ProcessWaitCallback(void* parameter, BOOLEAN)
{
	static_cast<TaskbarAppearanceService *>(parameter)->OnProcessDied();
}

void TaskbarAppearanceService::RemoveBackgroundSubclass(HWND taskbar)
{
	if (m_SubclassedWindows.contains(taskbar) &&
		RemoveWindowSubclass(taskbar, TaskbarSubclassProc, reinterpret_cast<UINT_PTR>(taskbar)))
		m_SubclassedWindows.erase(taskbar);
}

void TaskbarAppearanceService::EnsureSubclass(HWND taskbar)
{
	if (!m_SubclassedWindows.contains(taskbar))
	{
		if (SetWindowSubclass(taskbar, TaskbarSubclassProc, reinterpret_cast<UINT_PTR>(taskbar), reinterpret_cast<DWORD_PTR>(this)))
		{
			m_SubclassedWindows.insert(taskbar);
		}
	}
}

LRESULT TaskbarAppearanceService::TaskbarSubclassProc(HWND hWnd, UINT uMsg, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR dwRefData)
{
	switch (uMsg)
	{
	case WM_PAINT:
	{
		RECT rect;
		if (GetClientRect(hWnd, &rect))
		{
			if (wil::unique_hdc_window dc { wil::window_dc(GetDCEx(hWnd, nullptr, DCX_WINDOW | DCX_CACHE), hWnd) })
			{
				FillRect(dc.get(), &rect, reinterpret_cast<HBRUSH>(GetStockObject(BLACK_BRUSH)));
			}
		}

		break;
	}

	case WM_NCDESTROY:
		reinterpret_cast<TaskbarAppearanceService*>(dwRefData)->m_SubclassedWindows.erase(hWnd);
		break;
	}

	return DefSubclassProc(hWnd, uMsg, wParam, lParam);
}
