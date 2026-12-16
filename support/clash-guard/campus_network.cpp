// Compiled into the Windows Clash Verge client so startup and every enable request
// inspect the current interfaces, even when the NetCenter tray is closed.
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <iphlpapi.h>
#include <netioapi.h>
#include <netlistmgr.h>
#include <wlanapi.h>
#include <wrl/client.h>
#include <cstring>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {
constexpr ULONG campus_mask = 0xffff0000;
constexpr ULONG campus_prefix = 0xac1e0000;
constexpr ULONG wireless_gateway = 0xac1ec801;
constexpr ULONG wired_gateway = 0xac1eb101;
constexpr wchar_t enrollment[] = L"Software\\NetCenter\\CampusGuard";

struct Identity { bool enrolled = false; bool named = false; };

bool campus_link(ULONG type, ULONG ip, ULONG gateway, Identity profile, bool router_matches) {
    if ((ip & campus_mask) != campus_prefix || (gateway & campus_mask) != campus_prefix)
        return false;
    if (type != IF_TYPE_ETHERNET_CSMACD && type != IF_TYPE_IEEE80211) return false;
    if (profile.enrolled) return true;
    if (type == IF_TYPE_IEEE80211)
        return profile.named && gateway == wireless_gateway && (ip >> 11) == (gateway >> 11);
    return (profile.named || router_matches) && gateway == wired_gateway && (ip >> 8) == (gateway >> 8);
}

Identity network_identity(const GUID& adapter) {
    Identity result;
    ComPtr<INetworkListManager> manager;
    ComPtr<IEnumNetworkConnections> connections;
    if (FAILED(CoCreateInstance(CLSID_NetworkListManager, nullptr, CLSCTX_ALL,
                                IID_PPV_ARGS(&manager))) ||
        FAILED(manager->GetNetworkConnections(&connections))) return result;
    ComPtr<INetworkConnection> connection;
    while (connections->Next(1, &connection, nullptr) == S_OK) {
        GUID id{};
        ComPtr<INetwork> network;
        VARIANT_BOOL connected = VARIANT_FALSE;
        if (SUCCEEDED(connection->GetAdapterId(&id)) && id == adapter &&
            SUCCEEDED(connection->get_IsConnected(&connected)) && connected &&
            SUCCEEDED(connection->GetNetwork(&network))) {
            wchar_t key[39]{};
            DWORD approved = 0, size = sizeof(approved);
            if (SUCCEEDED(network->GetNetworkId(&id)) && StringFromGUID2(id, key, 39) &&
                RegGetValueW(HKEY_CURRENT_USER, enrollment, key, RRF_RT_REG_DWORD,
                             nullptr, &approved, &size) == ERROR_SUCCESS)
                result.enrolled |= approved == 1;
            BSTR name = nullptr;
            if (SUCCEEDED(network->GetName(&name)) && name) {
                result.named |= wcscmp(name, L"SCTU") == 0 || wcscmp(name, L"SCTU 4") == 0;
                SysFreeString(name);
            }
        }
        connection.Reset();
    }
    return result;
}

void refine_wifi_identity(const GUID& adapter, Identity& identity) {
    HANDLE client = nullptr;
    DWORD version = 0;
    if (WlanOpenHandle(2, nullptr, &version, &client) != ERROR_SUCCESS) return;
    void* data = nullptr;
    DWORD size = 0;
    if (WlanQueryInterface(client, &adapter, wlan_intf_opcode_current_connection, nullptr,
                           &size, &data, nullptr) == ERROR_SUCCESS) {
        const auto& ssid = static_cast<WLAN_CONNECTION_ATTRIBUTES*>(data)->wlanAssociationAttributes.dot11Ssid;
        if (ssid.uSSIDLength == 4 && memcmp(ssid.ucSSID, "SCTU", 4) == 0) identity.named = true;
        else identity = {};
        WlanFreeMemory(data);
    }
    WlanCloseHandle(client, nullptr);
}

ULONG ipv4(const SOCKET_ADDRESS& address) {
    if (!address.lpSockaddr || address.lpSockaddr->sa_family != AF_INET) return 0;
    return ntohl(reinterpret_cast<const sockaddr_in*>(address.lpSockaddr)->sin_addr.s_addr);
}

bool known_router(const IP_ADAPTER_ADDRESSES& adapter, const SOCKET_ADDRESS& gateway) {
    BYTE wired_router[6]{};
    DWORD size = sizeof(wired_router);
    if (RegGetValueW(HKEY_CURRENT_USER, enrollment, L"WiredGatewayMac", RRF_RT_REG_BINARY,
                     nullptr, wired_router, &size) != ERROR_SUCCESS || size != sizeof(wired_router))
        return false;
    MIB_IPNET_ROW2 entry{};
    entry.InterfaceLuid = adapter.Luid;
    entry.Address.Ipv4 = *reinterpret_cast<const sockaddr_in*>(gateway.lpSockaddr);
    return GetIpNetEntry2(&entry) == NO_ERROR && entry.State >= NlnsStale &&
        entry.PhysicalAddressLength == sizeof(wired_router) &&
        memcmp(entry.PhysicalAddress, wired_router, sizeof(wired_router)) == 0;
}

int inspect() {
    ULONG size = 16384;
    std::vector<BYTE> buffer;
    ULONG error = ERROR_BUFFER_OVERFLOW;
    for (int attempt = 0; attempt < 3 && error == ERROR_BUFFER_OVERFLOW; ++attempt) {
        buffer.resize(size);
        error = GetAdaptersAddresses(AF_INET, GAA_FLAG_INCLUDE_GATEWAYS, nullptr,
            reinterpret_cast<IP_ADAPTER_ADDRESSES*>(buffer.data()), &size);
    }
    if (error == ERROR_NO_DATA) return 0;
    if (error != NO_ERROR) return -1;
    for (auto a = reinterpret_cast<IP_ADAPTER_ADDRESSES*>(buffer.data()); a; a = a->Next) {
        if (a->OperStatus != IfOperStatusUp ||
            (a->IfType != IF_TYPE_ETHERNET_CSMACD && a->IfType != IF_TYPE_IEEE80211)) continue;
        MIB_IF_ROW2 row{};
        row.InterfaceLuid = a->Luid;
        if (GetIfEntry2(&row) != NO_ERROR || !row.InterfaceAndOperStatusFlags.HardwareInterface) continue;
        for (auto g = a->FirstGatewayAddress; g; g = g->Next) {
            ULONG gw = ipv4(g->Address);
            if ((gw & campus_mask) != campus_prefix) continue;
            auto profile = network_identity(row.InterfaceGuid);
            if (a->IfType == IF_TYPE_IEEE80211) refine_wifi_identity(row.InterfaceGuid, profile);
            bool router = a->IfType == IF_TYPE_ETHERNET_CSMACD && gw == wired_gateway && known_router(*a, g->Address);
            for (auto u = a->FirstUnicastAddress; u; u = u->Next) {
                if (campus_link(a->IfType, ipv4(u->Address), gw, profile, router)) return 1;
            }
        }
    }
    return 0;
}
}

extern "C" int netcenter_campus() noexcept {
    HRESULT apartment = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    int result = -1;
    try { result = inspect(); } catch (...) {}
    if (SUCCEEDED(apartment)) CoUninitialize();
    return result;
}

// Session-local, read-only status for NetCenter. Windows removes these objects
// automatically when the client exits, including abnormal termination.
extern "C" void netcenter_status(int campus, bool verified) {
    static HANDLE ready = CreateEventW(nullptr, TRUE, TRUE, L"Local\\NetCenter.ClashGuard.Ready");
    static HANDLE limited = CreateEventW(nullptr, TRUE, FALSE, L"Local\\NetCenter.ClashGuard.Campus");
    static HANDLE uncertain = CreateEventW(nullptr, TRUE, FALSE, L"Local\\NetCenter.ClashGuard.Pending");
    if (ready) SetEvent(ready);
    if (limited) (campus > 0 ? SetEvent : ResetEvent)(limited);
    if (uncertain) (verified ? ResetEvent : SetEvent)(uncertain);
}
