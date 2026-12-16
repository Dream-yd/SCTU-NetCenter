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
    requested && network() != 1
}

pub(crate) fn check(patch: &IVerge) -> Result<()> {
    if (patch.enable_system_proxy == Some(true) || patch.enable_tun_mode == Some(true)) && network() == 1 {
        bail!("NetCenter：已连接 SCTU 校园网，系统代理和 TUN 已锁定。");
    }
    Ok(())
}

pub(crate) fn clear_on_campus(config: &mut IVerge) -> bool {
    if check(config).is_ok() {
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

async fn reconcile() -> bool {
    let lock = Config::lock_config_write().await;
    let config = Config::verge().await.data_arc();
    let proxy = clash_owns_proxy(&config).await;
    let clear_proxy = config.enable_system_proxy == Some(true) || matches!(proxy, Ok(true));
    let mut verified = matches!(proxy, Ok(false)) && !clear_proxy;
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
    if clear_tun && network() == 1 {
        let patch = IVerge { enable_tun_mode: Some(false), ..IVerge::default() };
        let _ = super::config::apply_verge_patch_locked(&lock, &patch, false).await;
    }
    verified
}

pub(crate) async fn watch() {
    loop {
        let campus = network();
        let verified = match campus {
            1 => reconcile().await,
            0 => true,
            _ => false,
        };
        unsafe { netcenter_status(campus, verified) };
        tokio::time::sleep(Duration::from_secs(1)).await;
    }
}
