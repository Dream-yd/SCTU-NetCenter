#include "../support/clash-guard/campus_network.cpp"
#include <cassert>
#include <cstdio>

int main() {
    constexpr ULONG wifi = IF_TYPE_IEEE80211, lan = IF_TYPE_ETHERNET_CSMACD;
    Identity known{true, true}, named{false, true}, other{};
    assert(campus_link(wifi, 0xac1ec807, wireless_gateway, named, false));
    assert(campus_link(lan, 0xac1eb107, wired_gateway, known, false));
    assert(campus_link(lan, 0xac1eb107, wired_gateway, other, true));
    assert(campus_link(lan, 0xac1ed6f1, 0xac1ed601, known, false));
    assert(!campus_link(wifi, 0xc0a82b05, 0xc0a82b01, other, false));
    assert(!campus_link(lan, 0xac1eb107, wired_gateway, other, false));
    assert(!campus_link(wifi, 0xac1ec807, wireless_gateway, other, false));
    assert(!campus_link(wifi, 0xac1eb107, wired_gateway, named, false));
    assert(!campus_link(IF_TYPE_TUNNEL, 0xac1eb107, wired_gateway, known, true));
    assert(!campus_link(lan, 0xac1eb107, 0, known, true));
    printf("10 policy checks passed; live network classification = %d\n", netcenter_campus());
}
