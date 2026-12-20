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
#include <cwchar>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {
constexpr ULONG campus_mask = 0xffff0000;
constexpr ULONG campus_prefix = 0xac1e0000;
constexpr ULONG wireless_gateway = 0xac1ec801;
constexpr ULONG wired_gateway = 0xac1eb101;
constexpr wchar_t enrollment[] = L"Software\\NetCenter\\CampusGuard";

enum Verdict : int { pending = -1, away = 0, campus = 1 };

Verdict combine(Verdict current, Verdict next) {
    if (current == campus || next == campus) return campus;
    return current == pending || next == pending ? pending : away;
}

struct Identity { bool enrolled = false; bool named = false; bool unresolved = false; };

// Windows may append a decimal suffix to distinguish network profiles.
// A WLAN SSID has an explicit byte count and is not necessarily NUL-terminated.
template<class Char>
bool campus_name(const Char* name, size_t count) {
    if (count < 4 || name[0] != 'S' || name[1] != 'C' || name[2] != 'T' || name[3] != 'U') return false;
    if (count == 4) return true;
    if (count < 6 || name[4] != ' ') return false;
    for (size_t i = 5; i < count; ++i)
        if (name[i] < '0' || name[i] > '9') return false;
    return true;
}

void set_ssid(Identity& identity, const DOT11_SSID& ssid) {
    // A live SSID supersedes a cached name, never an approved NetworkId.
    identity.named = ssid.uSSIDLength <= sizeof(ssid.ucSSID) && campus_name(ssid.ucSSID, ssid.uSSIDLength);
}

bool physical_link(ULONG type, bool hardware) {
    return hardware && (type == IF_TYPE_ETHERNET_CSMACD || type == IF_TYPE_IEEE80211);
}

// Never combine an address from one adapter with another adapter's gateway.
struct LinkEvidence {
    ULONG type;
    bool addressed = false, routed = false;
    bool campus_ip = false, campus_gateway = false;
    bool default_range = false, default_gateway = false, registered_router = false;

    void address(ULONG ip) {
        if (!ip || (ip >> 16) == 0xa9fe) return; // DHCP still waiting, including APIPA
        addressed = true;
        campus_ip |= (ip & campus_mask) == campus_prefix;
        default_range |= type == IF_TYPE_IEEE80211 ? (ip >> 11) == (wireless_gateway >> 11)
                                                 : (ip >> 8) == (wired_gateway >> 8);
    }

    void gateway(ULONG gw, bool known) {
        if (!gw) return;
        routed = true;
        campus_gateway |= (gw & campus_mask) == campus_prefix;
        default_gateway |= gw == (type == IF_TYPE_IEEE80211 ? wireless_gateway : wired_gateway);
        registered_router |= type == IF_TYPE_ETHERNET_CSMACD && gw == wired_gateway && known;
    }

    bool candidate() const {
        return (!addressed || campus_ip) && (!routed || campus_gateway);
    }

    Verdict classify(Identity profile) const {
        if (!candidate()) return away;
        if (!addressed || !routed)
            return profile.enrolled || profile.named || registered_router || campus_ip || campus_gateway
                ? pending : away;
        if (profile.enrolled || (default_range && default_gateway && (profile.named || registered_router)))
            return campus;
        return profile.unresolved ? pending : away;
    }
};

Identity network_identity(const GUID& adapter) {
    Identity result;
    result.unresolved = true;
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
            if (SUCCEEDED(network->GetNetworkId(&id)) && StringFromGUID2(id, key, 39)) {
                const auto status = RegGetValueW(HKEY_CURRENT_USER, enrollment, key, RRF_RT_REG_DWORD,
                                                 nullptr, &approved, &size);
                result.enrolled |= status == ERROR_SUCCESS && approved == 1;
                if (status == ERROR_SUCCESS || status == ERROR_FILE_NOT_FOUND || status == ERROR_PATH_NOT_FOUND)
                    result.unresolved = false;
            }
            BSTR name = nullptr;
            if (SUCCEEDED(network->GetName(&name)) && name) {
                result.named |= campus_name(name, SysStringLen(name));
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
        if (data && size >= sizeof(WLAN_CONNECTION_ATTRIBUTES))
            set_ssid(identity, static_cast<WLAN_CONNECTION_ATTRIBUTES*>(data)->wlanAssociationAttributes.dot11Ssid);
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
        error = GetAdaptersAddresses(AF_INET, GAA_FLAG_INCLUDE_GATEWAYS | GAA_FLAG_INCLUDE_ALL_INTERFACES, nullptr,
            reinterpret_cast<IP_ADAPTER_ADDRESSES*>(buffer.data()), &size);
    }
    if (error == ERROR_NO_DATA) return away;
    if (error != NO_ERROR) return pending;
    Verdict result = away;
    for (auto a = reinterpret_cast<IP_ADAPTER_ADDRESSES*>(buffer.data()); a; a = a->Next) {
        if (a->OperStatus != IfOperStatusUp ||
            (a->IfType != IF_TYPE_ETHERNET_CSMACD && a->IfType != IF_TYPE_IEEE80211)) continue;
        MIB_IF_ROW2 row{};
        row.InterfaceLuid = a->Luid;
        if (GetIfEntry2(&row) != NO_ERROR) {
            result = combine(result, pending);
            continue;
        }
        if (!physical_link(a->IfType, row.InterfaceAndOperStatusFlags.HardwareInterface)) continue;
        LinkEvidence link{a->IfType};
        for (auto u = a->FirstUnicastAddress; u; u = u->Next)
            link.address(ipv4(u->Address));
        for (auto g = a->FirstGatewayAddress; g; g = g->Next) {
            ULONG gw = ipv4(g->Address);
            bool router = a->IfType == IF_TYPE_ETHERNET_CSMACD && gw == wired_gateway && known_router(*a, g->Address);
            link.gateway(gw, router);
        }
        if (!link.candidate()) continue;
        auto profile = network_identity(row.InterfaceGuid);
        if (a->IfType == IF_TYPE_IEEE80211) refine_wifi_identity(row.InterfaceGuid, profile);
        result = combine(result, link.classify(profile));
        if (result == campus) break;
    }
    return result;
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
    static HANDLE uncertain = CreateEventW(nullptr, TRUE, TRUE, L"Local\\NetCenter.ClashGuard.Pending");
    static HANDLE limited = CreateEventW(nullptr, TRUE, FALSE, L"Local\\NetCenter.ClashGuard.Campus");
    // Mark pending before changing the campus flag. Publish Ready only after
    // the other two events have been created and initialized for this session.
    if (uncertain && !verified) SetEvent(uncertain);
    if (limited) (campus > 0 ? SetEvent : ResetEvent)(limited);
    if (uncertain && verified) ResetEvent(uncertain);
    static HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, L"Local\\NetCenter.ClashGuard.Ready");
    if (ready && limited && uncertain) SetEvent(ready);
}
