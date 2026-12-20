use crate::{
    config::{Config, IVerge, MixedPort},
    core::handle::Handle,
    utils::server,
};
use anyhow::{Result, bail};
use std::time::Duration;
use sysproxy::{Autoproxy, Sysproxy};

unsafe extern "C" {
    fn netcenter_campus() -> i32;
    fn netcenter_status(campus: i32, verified: bool);
}

pub(crate) fn network() -> i32 {
    // No pointers cross the ABI. The native probe only reads Windows network state.
    unsafe { netcenter_campus() }
}

pub(crate) fn allow(requested: bool) -> bool {
    requested && network() == 0
}

fn enabling(patch: &IVerge) -> bool {
    patch.enable_system_proxy == Some(true) || patch.enable_tun_mode == Some(true)
}

pub(crate) fn check(patch: &IVerge) -> Result<()> {
    if enabling(patch) {
        match network() {
            0 => {}
            1 => bail!("NetCenter：已连接 SCTU 校园网，系统代理和 TUN 已锁定。"),
            _ => bail!("NetCenter：正在核验网络，暂不能开启系统代理或 TUN。"),
        }
    }
    Ok(())
}

pub(crate) fn clear_on_campus(config: &mut IVerge) -> bool {
    // A transient enumeration error can veto activation, but cannot erase
    // the user's saved settings during startup or a restore.
    if !enabling(config) || network() != 1 {
        return false;
    }
    config.enable_system_proxy = Some(false);
    config.enable_tun_mode = Some(false);
    true
}

async fn clash_owns_proxy(verge: &IVerge) -> Result<bool> {
    let host = verge.proxy_host.as_deref().unwrap_or("127.0.0.1");
    let global = Sysproxy::get_system_proxy()?;
    if global.enable && global.host == host && global.port == MixedPort::desired().await {
        return Ok(true);
    }
    let pac = Autoproxy::get_auto_proxy()?;
    Ok(pac.enable && pac.url == format!("http://{host}:{}/commands/pac", server::embedded_server_port()?))
}

fn report(campus: i32, verified: bool) {
    unsafe { netcenter_status(campus, verified) };
}

async fn reconcile() -> bool {
    let lock = Config::lock_config_write().await;
    let config = Config::verge().await.data_arc();
    let proxy = clash_owns_proxy(&config).await;
    let clear_proxy = config.enable_system_proxy == Some(true) || matches!(proxy, Ok(true));
    let mut verified = matches!(proxy, Ok(false)) && !clear_proxy;
    if !verified {
        report(1, false);
    }
    if clear_proxy && network() == 1 {
        let patch = IVerge { enable_system_proxy: Some(false), ..IVerge::default() };
        let _ = super::config::apply_verge_patch_locked(&lock, &patch, false).await;
    }
    // A stopped or unreachable Core cannot confirm TUN. Keep status pending and
    // retry. A failed Core read must never prevent the independent proxy disable.
    let live = tokio::time::timeout(Duration::from_secs(1), Handle::mihomo().get_base_config()).await;
    let live_tun = live.ok().and_then(Result::ok).map(|c| c.tun.enable);
    let clear_tun = config.enable_tun_mode == Some(true) || live_tun == Some(true);
    verified &= live_tun == Some(false) && !clear_tun;
    if !verified {
        report(1, false);
    }
    if clear_tun && network() == 1 {
        let patch = IVerge { enable_tun_mode: Some(false), ..IVerge::default() };
        let _ = super::config::apply_verge_patch_locked(&lock, &patch, false).await;
    }
    verified
}

pub(crate) async fn watch() {
    let mut locked = false;
    loop {
        let campus = network();
        if campus == 1 {
            // A slow config lock or core read must not leave OffCampus visible
            // after a transition. Avoid pulsing Pending on every stable poll.
            if !locked {
                report(1, false);
            }
            let verified = reconcile().await;
            let current = network();
            locked = current == 1 && verified;
            report(current, current == 0 || locked);
        } else {
            locked = false;
            report(campus, campus == 0);
        }
        tokio::time::sleep(Duration::from_secs(1)).await;
    }
}
