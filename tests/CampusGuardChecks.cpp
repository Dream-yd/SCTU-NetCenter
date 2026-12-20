#include "../support/clash-guard/campus_network.cpp"
#include <cassert>
#include <cstdio>

static Verdict classify(ULONG type, ULONG ip, ULONG gw, Identity profile, bool router = false, bool hardware = true) {
    if (!physical_link(type, hardware)) return away;
    LinkEvidence link{type};
    link.address(ip);
    link.gateway(gw, router);
    return link.classify(profile);
}

static bool flag(const wchar_t* name) {
    HANDLE event = OpenEventW(SYNCHRONIZE, FALSE, name);
    assert(event);
    const auto state = WaitForSingleObject(event, 0);
    assert(state == WAIT_TIMEOUT || state == WAIT_OBJECT_0);
    CloseHandle(event);
    return state == WAIT_OBJECT_0;
}

int main() {
    constexpr ULONG wifi = IF_TYPE_IEEE80211, lan = IF_TYPE_ETHERNET_CSMACD;
    Identity known{true, true}, named{false, true}, other{};
    for (auto name : {L"SCTU", L"SCTU 2", L"SCTU 14"})
        assert(campus_name(name, std::wcslen(name)));
    for (auto name : {L"SCT", L"SCTU ", L"SCTU guest", L"SCTU 2x", L"SCTU-2", L"xSCTU"})
        assert(!campus_name(name, std::wcslen(name)));
    DOT11_SSID renamed{5, {'o', 't', 'h', 'e', 'r'}};
    set_ssid(known, renamed);
    assert(known.enrolled && !known.named);
    assert(classify(wifi, 0xac1ec807, wireless_gateway, named) == campus);
    assert(classify(lan, 0xac1eb107, wired_gateway, known) == campus);
    assert(classify(lan, 0xac1eb107, wired_gateway, other, true) == campus);
    assert(classify(lan, 0xac1ed6f1, 0xac1ed601, known) == campus);
    assert(classify(wifi, 0xac1ed6f1, 0xac1ed601, known) == campus);
    assert(classify(wifi, 0xc0a82b05, 0xc0a82b01, known) == away);
    assert(classify(lan, 0xac1eb107, wired_gateway, other) == away);
    assert(classify(wifi, 0xac1ec807, wireless_gateway, other) == away);
    assert(classify(wifi, 0xac1eb107, wired_gateway, named) == away);
    assert(classify(IF_TYPE_TUNNEL, 0xac1eb107, wired_gateway, known, true) == away);
    assert(classify(lan, 0xac1eb107, wired_gateway, known, true, false) == away);
    assert(classify(lan, 0xac1eb107, 0, known) == pending);
    assert(classify(wifi, 0xa9fe0102, 0, named) == pending);
    assert(classify(wifi, 0, 0, known) == pending);
    assert(classify(wifi, 0, 0, other) == away);
    assert(classify(lan, 0xac1eb107, wired_gateway, {false, false, true}) == pending);
    const auto home = classify(wifi, 0xc0a82b05, 0xc0a82b01, other);
    const auto school = classify(lan, 0xac1eb107, wired_gateway, known);
    assert(combine(home, school) == campus && combine(school, home) == campus);
    assert(combine(pending, school) == campus && combine(home, pending) == pending);
    assert(combine(classify(wifi, 0xac1ec807, 0, named), classify(lan, 0, wired_gateway, named)) == pending);
    LinkEvidence multi{wifi};
    multi.address(0xc0a82b05);
    multi.address(0xac1ec807);
    multi.gateway(0xc0a82b01, false);
    multi.gateway(wireless_gateway, false);
    assert(multi.classify(named) == campus);

    // Run only in the isolated VM, never write into an existing guard session.
    const auto ready = L"Local\\NetCenter.ClashGuard.Ready";
    const auto waiting = L"Local\\NetCenter.ClashGuard.Pending";
    const auto limited = L"Local\\NetCenter.ClashGuard.Campus";
    for (auto name : {ready, waiting, limited}) {
        HANDLE existing = OpenEventW(SYNCHRONIZE, FALSE, name);
        if (existing || GetLastError() != ERROR_FILE_NOT_FOUND) return 2;
    }
    netcenter_status(0, true);
    assert(flag(ready) && !flag(waiting) && !flag(limited));
    netcenter_status(1, false);
    assert(flag(ready) && flag(waiting) && flag(limited));
    netcenter_status(1, true);
    assert(flag(ready) && !flag(waiting) && flag(limited));
    netcenter_status(-1, false);
    assert(flag(ready) && flag(waiting) && !flag(limited));
    netcenter_status(0, true);
    assert(flag(ready) && !flag(waiting) && !flag(limited));
    printf("Native guard classification and event checks passed; VM network classification = %d\n", netcenter_campus());
}
