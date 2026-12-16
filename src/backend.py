"""JSON entry point for the tray and the headless event handler."""
import contextlib
import importlib.util
import io
import json
import os
import sys
from pathlib import Path

from account_store import AccountStore, DefaultStore
from auth_bridge import authenticate
from profile_lock import profile_lock

DATA = Path(os.environ.get("NETCENTER_DATA_DIR") or Path.home() / ".netcenter-next")
LEGACY = Path(r"E:\CampusAuth")
CAMPUS = Path(os.environ.get("NETCENTER_CAMPUS_DIR") or (
    LEGACY if not os.environ.get("NETCENTER_DATA_DIR") and (LEGACY / "campus_auth.py").is_file()
    and (LEGACY / "config.json").is_file() else DATA / "campus"))
BUNDLED = Path(__file__).resolve().parents[1] / "support" / "campus-auth" / "campus_auth.py"


def profile_write_lock(timeout=15):
    return profile_lock(DATA, timeout)


def run(request):
    if not isinstance(request, dict) or not isinstance(request.get("action"), str):
        raise ValueError("请求格式不正确")
    action = request["action"]
    with profile_write_lock():
        if action not in {"auto", "auth"}:
            return _run(request)
        name = _run({"action": "list"})["default"] if action == "auto" else request.get("name")
        if not name:
            raise ValueError("尚未设置默认账号" if action == "auto" else "请先选择账号")
        account = AccountStore(DATA / "accounts.json").get(name)
    # Never hold the profile lock during a network operation.
    return _authenticate(account)


def _run(request):
    store = AccountStore(DATA / "accounts.json")
    defaults = DefaultStore(DATA / "default.json")
    action = request["action"]
    if action == "list":
        accounts = store.list()
        return {"ok": True, "accounts": accounts, "default": defaults.selected(accounts)}
    if action == "select_default":
        if not any(item["name"] == request["name"] for item in store.list()):
            raise ValueError("账号不存在")
        defaults.select(request["name"])
    elif action == "clear_default":
        defaults.select(None)
    elif action == "import_existing":
        if store.list():
            raise ValueError("已有账号，未覆盖")
        cfg = json.loads((CAMPUS / "config.json").read_text(encoding="utf-8-sig"))
        user, password = cfg.get("user_id"), cfg.get("password")
        if not user or not password:
            raise ValueError("原校园网账号或密码为空")
        store.save("原校园网账号", user, password)
        defaults.select("原校园网账号")
    elif action == "save":
        store.save(request["name"], request["username"], request["password"])
    elif action == "delete":
        if _run({"action": "list"})["default"] == request["name"]:
            defaults.select(None)
        store.delete(request["name"])
    else:
        raise ValueError("不支持的操作")
    return _run({"action": "list"}) if request.get("includeProfiles") else {"ok": True}


def _authenticate(account):
    CAMPUS.mkdir(parents=True, exist_ok=True)
    external = CAMPUS / "campus_auth.py"
    script = external if external.is_file() else BUNDLED
    os.environ["NETCENTER_CAMPUS_DIR"] = str(CAMPUS)
    with contextlib.redirect_stdout(io.StringIO()):
        spec = importlib.util.spec_from_file_location("campus_auth", script)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        result = authenticate(module, account, CAMPUS / "config.json")
    return {"ok": result["code"] == 0, **result}


def main():
    try:
        response = run(json.load(sys.stdin))
    except json.JSONDecodeError:
        response = {"ok": False, "message": "请求或本地配置不是有效的 JSON"}
    except KeyError:
        response = {"ok": False, "message": "账号不存在或请求字段不完整"}
    except PermissionError:
        response = {"ok": False, "message": "文件正在使用或无写入权限，请稍后重试并检查数据目录。"}
    except (ValueError, TimeoutError) as error:
        response = {"ok": False, "message": str(error)}
    except Exception:
        response = {"ok": False, "message": "校园网服务异常，请检查依赖、配置和数据目录权限。"}
    print(json.dumps(response, ensure_ascii=False))


if __name__ == "__main__":
    main()
