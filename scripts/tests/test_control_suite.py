#!/usr/bin/env python3
"""
USBAnywhere Control Suite - Automated Unit & Integration Tests
Validates the unified usbanywhere-ctl management tool across macOS and Linux.
"""
import os
import sys
import subprocess
import json
import unittest

import importlib.machinery
import importlib.util
from unittest import mock

SCRIPT_PATH = os.path.join(os.path.dirname(__file__), "..", "usbanywhere-ctl")


def _load_ctl_module():
    loader = importlib.machinery.SourceFileLoader("usbanywhere_ctl_mod", SCRIPT_PATH)
    spec = importlib.util.spec_from_loader("usbanywhere_ctl_mod", loader)
    mod = importlib.util.module_from_spec(spec)
    loader.exec_module(mod)
    return mod

class TestControlSuite(unittest.TestCase):

    def test_script_exists_and_is_executable(self):
        self.assertTrue(os.path.exists(SCRIPT_PATH), f"usbanywhere-ctl not found at {SCRIPT_PATH}")

    def test_status_json_output(self):
        res = subprocess.run([sys.executable, SCRIPT_PATH, "status", "--json"],
                             capture_output=True, text=True, encoding="utf-8", timeout=120)
        self.assertEqual(res.returncode, 0, f"Error running status: {res.stderr}")
        data = json.loads(res.stdout)
        self.assertIn("os", data)
        self.assertIn("service_manager", data)
        self.assertIn("port_active", data)
        self.assertIn("lan_ip", data)
        self.assertIn("devices", data)
        self.assertIsInstance(data["devices"], list)

    def test_doctor_execution(self):
        res = subprocess.run([sys.executable, SCRIPT_PATH, "doctor"],
                             capture_output=True, text=True, encoding="utf-8", timeout=120)
        self.assertEqual(res.returncode, 0, f"Doctor exited with error: {res.stderr}")
        self.assertIn("USBAnywhere System Doctor", res.stdout)
        self.assertIn("Operating System:", res.stdout)

    def test_list_devices(self):
        res = subprocess.run([sys.executable, SCRIPT_PATH, "list"],
                             capture_output=True, text=True, encoding="utf-8", timeout=120)
        self.assertEqual(res.returncode, 0, f"List devices failed: {res.stderr}")
        self.assertIn("Discovered USB Peripherals", res.stdout)

    def test_share_device_linux_fails_when_device_absent(self):
        mod = _load_ctl_module()
        with mock.patch.object(mod.os.path, "exists", return_value=False), \
             mock.patch.object(mod, "_wait_udev_settle"):
            ok = mod._share_device_linux("1-1.3", "/usr/sbin/usbip")
        self.assertFalse(ok)
        self.assertIn("not found on USB bus", mod._last_bind_error.get("1-1.3", ""))

    def test_busid_lock_per_device_serialization(self):
        mod = _load_ctl_module()
        l1 = mod._get_busid_lock("1-1.3")
        l1_again = mod._get_busid_lock("1-1.3")
        l2 = mod._get_busid_lock("1-1.4")
        self.assertIs(l1, l1_again)
        self.assertIsNot(l1, l2)

    def test_sudo_rerun_uses_explicit_subcommand(self):
        mod = _load_ctl_module()
        cmd = mod.build_sudo_command("connect", "192.0.2.2", "1-1")
        self.assertEqual(cmd[0], "sudo")
        self.assertEqual(cmd[1], sys.executable)
        self.assertEqual(os.path.realpath(cmd[2]), os.path.realpath(SCRIPT_PATH))
        self.assertEqual(cmd[3:], ["connect", "192.0.2.2", "1-1"])

    def test_rerun_with_sudo_has_no_timeout_and_handles_ctrl_c(self):
        mod = _load_ctl_module()
        with mock.patch.object(mod.shutil, "which", return_value="/usr/bin/sudo"), \
             mock.patch.object(mod.subprocess, "run", return_value=mock.Mock(returncode=0)) as run:
            self.assertTrue(mod.rerun_with_sudo("start"))
        self.assertNotIn("timeout", run.call_args.kwargs)
        with mock.patch.object(mod.shutil, "which", return_value="/usr/bin/sudo"), \
             mock.patch.object(mod.subprocess, "run", side_effect=KeyboardInterrupt):
            self.assertFalse(mod.rerun_with_sudo("start"))
        with mock.patch.object(mod.shutil, "which", return_value=None):
            self.assertFalse(mod.rerun_with_sudo("start"))

    def test_privileged_actions_rerun_with_their_own_arguments(self):
        mod = _load_ctl_module()
        cases = [
            (lambda: mod.connect_remote_device(" 192.0.2.2 ", "1-1"), ("connect", "192.0.2.2", "1-1")),
            (lambda: mod.disconnect_remote_device("3"), ("disconnect", "3")),
            (lambda: mod.unshare_device("1-2"), ("unshare", "1-2")),
            (lambda: mod.start_service(), ("start",)),
            (lambda: mod.stop_service(), ("stop",)),
        ]
        for call, expected in cases:
            with mock.patch.object(mod, "IS_LINUX", True), \
                 mock.patch.object(mod, "is_root", return_value=False), \
                 mock.patch.object(mod, "rerun_with_sudo", return_value=True) as rerun:
                self.assertTrue(call())
            rerun.assert_called_once_with(*expected)

    def test_connect_reports_failure_written_to_stderr(self):
        mod = _load_ctl_module()

        def fake_result(cmd, timeout=30):
            if "attach" in cmd:
                return 1, "", "usbip: error: Attach Request for 1-1 failed - Device busy (exported)"
            return 0, "", ""

        with mock.patch.object(mod, "IS_LINUX", True), \
             mock.patch.object(mod, "is_root", return_value=True), \
             mock.patch.object(mod, "run_cmd", return_value=""), \
             mock.patch.object(mod, "run_cmd_result", side_effect=fake_result), \
             mock.patch.object(mod, "send_control_command", return_value=None), \
             mock.patch.object(mod.shutil, "which", return_value="/usr/sbin/usbip"):
            self.assertFalse(mod.connect_remote_device("192.0.2.2", "1-1"))

    def test_choose_item_by_number_text_and_cancel(self):
        mod = _load_ctl_module()
        items = ["192.0.2.2", "192.0.2.3"]
        with mock.patch("builtins.input", side_effect=["2"]):
            self.assertEqual(mod.choose_item("server", items, mod.is_valid_host, "an IP"), "192.0.2.3")
        with mock.patch("builtins.input", side_effect=["9", "1"]):
            self.assertEqual(mod.choose_item("server", items, mod.is_valid_host, "an IP"), "192.0.2.2")
        with mock.patch("builtins.input", side_effect=["10.0.0.5"]):
            self.assertEqual(mod.choose_item("server", items, mod.is_valid_host, "an IP"), "10.0.0.5")
        for answer in (["q"], [""], KeyboardInterrupt, EOFError):
            with mock.patch("builtins.input", side_effect=answer):
                with self.assertRaises(mod.PromptCancelled):
                    mod.choose_item("server", items, mod.is_valid_host, "an IP")

    def test_dashboard_survives_ctrl_c_and_q_in_connect_flow(self):
        mod = _load_ctl_module()
        answers = iter(["9", "q", "9", KeyboardInterrupt, KeyboardInterrupt])

        def fake_input(prompt=""):
            value = next(answers)
            if value is KeyboardInterrupt:
                raise KeyboardInterrupt
            return value

        with mock.patch("builtins.input", side_effect=fake_input), \
             mock.patch.object(mod.os, "system"), \
             mock.patch.object(mod, "get_service_status", return_value={
                 "os": "Linux", "service_manager": "systemd", "running": False, "port_active": False}), \
             mock.patch.object(mod, "get_lan_ip", return_value="192.0.2.10"), \
             mock.patch.object(mod, "list_devices", return_value=[]), \
             mock.patch.object(mod, "get_attached_ports", return_value=([], None)), \
             mock.patch.object(mod, "scan_network_servers", return_value=[("192.0.2.2", "host")]), \
             mock.patch.object(mod, "list_remote_devices") as list_remote, \
             mock.patch.object(mod, "connect_remote_device") as connect:
            mod.render_dashboard("both")
        list_remote.assert_not_called()
        connect.assert_not_called()

    def test_client_mode_hides_server_actions(self):
        mod = _load_ctl_module()
        answers = iter(["3", "1", "q"])
        with mock.patch("builtins.input", side_effect=lambda prompt="": next(answers)), \
             mock.patch.object(mod.os, "system"), \
             mock.patch.object(mod, "get_service_status", return_value={
                 "os": "Linux", "service_manager": "systemd", "running": False, "port_active": False}), \
             mock.patch.object(mod, "get_lan_ip", return_value="192.0.2.10"), \
             mock.patch.object(mod, "list_devices", return_value=["  1-1    : Mouse (046d:c077)"]), \
             mock.patch.object(mod, "get_attached_ports", return_value=([], None)), \
             mock.patch.object(mod, "share_device") as share, \
             mock.patch.object(mod, "start_service") as start:
            mod.render_dashboard("client")
        share.assert_not_called()
        start.assert_not_called()

    def test_role_is_saved_in_invoking_users_home_under_sudo(self):
        import tempfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as home:
            fake_pw = mock.Mock(pw_dir=home)
            with mock.patch.dict(os.environ, {"SUDO_USER": "someone"}), \
                 mock.patch.object(mod, "is_root", return_value=True), \
                 mock.patch("pwd.getpwnam", return_value=fake_pw), \
                 mock.patch.object(mod.os, "chown"):
                self.assertEqual(mod._role_config_path(), os.path.join(home, ".config", "usbanywhere", "ctl.json"))
                self.assertTrue(mod.save_role("client"))
                self.assertEqual(mod.load_role(), "client")

    def test_relaunch_skips_sudo_v_when_nopasswd_works(self):
        mod = _load_ctl_module()
        calls = []

        def fake_run(cmd, **kwargs):
            calls.append(cmd)
            return mock.Mock(returncode=0)

        with mock.patch.object(mod, "is_root", return_value=False), \
             mock.patch.object(mod, "IS_LINUX", True), \
             mock.patch.object(mod.sys.stdin, "isatty", return_value=True), \
             mock.patch.object(mod.shutil, "which", return_value="/usr/bin/sudo"), \
             mock.patch("builtins.input", return_value="y"), \
             mock.patch.object(mod.subprocess, "run", side_effect=fake_run), \
             mock.patch.object(mod.os, "execvp") as execvp:
            mod.offer_sudo_relaunch("client")
        self.assertEqual(calls, [["sudo", "-n", "true"]])
        execvp.assert_called_once()
        self.assertEqual(execvp.call_args.args[1][-1], "dashboard")

    def test_extract_busid_and_host_validation(self):
        mod = _load_ctl_module()
        self.assertEqual(mod.extract_busid("  1-1.2    : Logitech Mouse (046d:c077)"), "1-1.2")
        self.assertIsNone(mod.extract_busid("Bus 001 Device 002: ID 046d:c077"))
        self.assertFalse(mod.is_valid_host("-h"))
        self.assertTrue(mod.is_valid_host("raspberrypi.local"))

class FakeVhci:
    """Fake vhci_hcd sysfs + usbip binary for client/sleep-guard tests."""

    def __init__(self, root, nports=4):
        self.root = root
        self.dir = os.path.join(root, "vhci_hcd.0")
        os.makedirs(self.dir)
        self.ports = {p: None for p in range(nports)}   # port -> (ip, busid) or None
        self.errors = set()        # ports reported in ERROR state
        self.port_fails = False    # 'usbip port' exits non-zero
        self.hide_from_port = set()
        self.stuck = set()         # ports that ignore detach
        self.calls = []
        self.write()

    def write(self):
        lines = ["hub port sta spd dev      sockfd local_busid"]
        for p, dev in self.ports.items():
            if dev:
                st = 7 if p in self.errors else 6
                lines.append(f"hs  {p:04d} {st:03d} 002 00010004 000003 3-{p + 1}")
            else:
                lines.append(f"hs  {p:04d} 004 000 00000000 000000 0-0")
        with open(os.path.join(self.dir, "status"), "w", encoding="utf-8") as f:
            f.write("\n".join(lines) + "\n")

    def usbip_port_output(self):
        out = ["Imported USB devices", "===================="]
        for p, dev in self.ports.items():
            if dev and p not in self.hide_from_port:
                out += [f"Port {p:02d}: <Port in Use> at Full Speed(12Mbps)",
                        "       unknown vendor : unknown product (3537:1040)",
                        f"       3-{p + 1} -> usbip://{dev[0]}:3240/{dev[1]}",
                        "           -> remote bus/dev 001/004"]
        return "\n".join(out)

    def run(self, cmd, timeout):
        self.calls.append(list(cmd))
        name = os.path.basename(cmd[0])
        if name == "usbip" and cmd[1] == "port":
            if self.port_fails:
                return 1, "", "usbip: error: open vhci_driver"
            return 0, self.usbip_port_output(), ""
        if name == "usbip" and cmd[1] == "detach":
            p = int(cmd[3])
            if p not in self.stuck:
                self.ports[p] = None
                self.errors.discard(p)
                self.write()
            return 0, "", ""
        if name == "usbip" and cmd[1] == "attach":
            ip, busid = cmd[3], cmd[5]
            free = [p for p, d in self.ports.items() if d is None]
            self.ports[free[0]] = (ip, busid)
            self.write()
            return 0, "", ""
        return 0, "", ""

    def attach_calls(self):
        return [c for c in self.calls if c[:2] == ["/usr/bin/usbip", "attach"]]


class TestClientSleepGuard(unittest.TestCase):

    def setUp(self):
        import tempfile
        self.mod = _load_ctl_module()
        self.tmp = tempfile.TemporaryDirectory()
        self.vhci = FakeVhci(self.tmp.name)
        run_dir = os.path.join(self.tmp.name, "run")
        mod = self.mod
        self.patches = [
            mock.patch.object(mod, "VHCI_PLATFORM_GLOB", os.path.join(self.tmp.name, "vhci_hcd.*")),
            mock.patch.object(mod, "CLIENT_RUN_DIR", run_dir),
            mock.patch.object(mod, "CLIENT_LOCK_FILE", os.path.join(run_dir, "client.lock")),
            mock.patch.object(mod, "CLIENT_STATE_FILE", os.path.join(run_dir, "client-restore.json")),
            mock.patch.object(mod, "run_bounded", side_effect=self.vhci.run),
            mock.patch.object(mod.shutil, "which", side_effect=lambda b: f"/usr/bin/{b}"),
            mock.patch.object(mod, "send_control_command", return_value={"status": "OK"}),
            mock.patch.object(mod, "is_root", return_value=True),
            mock.patch.object(mod, "IS_LINUX", True),
            mock.patch.object(mod, "tcp_reachable", return_value=True),
            mock.patch.object(mod, "start_client_presence"),
        ]
        for p in self.patches:
            p.start()
        self.logs = []

    def tearDown(self):
        for p in reversed(self.patches):
            p.stop()
        self.tmp.cleanup()

    def log(self, level, msg):
        self.logs.append((level, msg))

    def test_vhci_status_parses_both_sysfs_formats(self):
        mod = self.mod
        self.vhci.ports[1] = ("10.0.0.5", "1-1")
        self.vhci.write()
        st = mod.read_vhci_status()
        self.assertEqual(st[1], {"status": 6, "local_busid": "3-2"})
        self.assertEqual(st[0]["status"], 4)
        with open(os.path.join(self.vhci.dir, "status"), "w", encoding="utf-8") as f:
            f.write("prt sta spd dev socket           local_busid\n"
                    "000 004 000 00000000 0000000000000000 0-0\n"
                    "001 006 002 00010004 ffff8881 3-2\n")
        self.assertEqual(mod.read_vhci_status()[1]["status"], 6)

    def test_no_vhci_controller_means_no_ports(self):
        import shutil as sh
        sh.rmtree(self.vhci.dir)
        self.assertEqual(self.mod.read_client_ports(), ([], None))

    def test_usbip_port_failure_is_not_no_devices(self):
        mod = self.mod
        self.vhci.ports[2] = ("10.0.0.5", "1-1")
        self.vhci.write()
        self.vhci.port_fails = True
        entries, err = mod.read_client_ports()
        self.assertIn("failed", err)
        self.assertEqual([e["port"] for e in entries], ["2"])
        # Nothing occupied but 'usbip port' failing is still an error, not "no devices"
        self.vhci.ports[2] = None
        self.vhci.write()
        entries, err = mod.read_client_ports()
        self.assertEqual(entries, [])
        self.assertTrue(err)
        with mock.patch("builtins.print") as pr:
            self.assertFalse(mod.disconnect_remote_device("all"))
        self.assertNotIn("No attached USB/IP client ports found", str(pr.call_args_list))

    def test_ports_missing_from_usbip_port_are_reported(self):
        mod = self.mod
        self.vhci.ports[0] = ("10.0.0.5", "1-1")
        self.vhci.ports[3] = ("10.0.0.5", "1-2")
        self.vhci.hide_from_port = {3}
        self.vhci.write()
        entries, err = mod.read_client_ports()
        self.assertIn("3", err)
        self.assertEqual(sorted(e["port"] for e in entries), ["0", "3"])

    def test_vhci_port_is_not_replaced_by_remote_tcp_port(self):
        mod = self.mod
        out = ("Port 02: <Port in Use> at Full Speed(12Mbps)\n"
               "       unknown vendor : unknown product (3537:1040)\n"
               "       3-3 -> usbip://10.0.0.5:13240/1-1\n")
        entry = mod.parse_client_ports(out)[0]
        self.assertEqual((entry["port"], entry["tcp_port"]), ("2", 13240))
        self.assertTrue(mod._same_remote(entry, "10.0.0.5", "1-1", 13240))
        self.assertFalse(mod._same_remote(entry, "10.0.0.5", "1-1", 3240))
        self.assertTrue(mod._same_remote(entry, "10.0.0.5", "1-1"))

    def test_disconnect_detaches_only_the_requested_vhci_port(self):
        mod = self.mod
        self.vhci.ports[1] = ("10.0.0.5", "1-1")
        self.vhci.ports[2] = ("10.0.0.5", "1-2")
        self.vhci.write()
        with mock.patch("builtins.print"):
            self.assertTrue(mod.disconnect_remote_device("2"))
        detached = [c for c in self.vhci.calls if c[1:2] == ["detach"]]
        self.assertEqual([c[-1] for c in detached], ["2"])
        self.assertEqual(self.vhci.ports[1], ("10.0.0.5", "1-1"))
        self.assertIsNone(self.vhci.ports[2])

    def test_already_attached_through_custom_tcp_port_reports_vhci_port(self):
        mod = self.mod
        self.vhci.ports[1] = ("10.0.0.5", "1-1")
        self.vhci.write()
        custom = self.vhci.usbip_port_output().replace(":3240/", ":13240/")
        with mock.patch.object(self.vhci, "usbip_port_output", return_value=custom):
            entries, err = mod.read_client_ports()
            self.assertIsNone(err)
            self.assertEqual([(e["port"], e["tcp_port"]) for e in entries], [("1", 13240)])
            self.assertEqual(mod.attach_remote_device("10.0.0.5", "1-1", tcp_port=13240),
                             (True, "already attached on port 1"))
        self.assertEqual(self.vhci.attach_calls(), [])

    def test_local_tunnel_never_sends_control_commands_to_this_machine(self):
        mod = self.mod
        for tcp_port, expected in ((13240, False), (3240, True)):
            with self.subTest(tcp_port=tcp_port):
                real_output = self.vhci.usbip_port_output
                listing = lambda: real_output().replace(":3240/", f":{tcp_port}/")
                with mock.patch.object(self.vhci, "usbip_port_output", side_effect=listing), \
                     mock.patch("builtins.print"):
                    self.vhci.ports[1] = ("127.0.0.1", "1-1")
                    self.vhci.write()
                    mod.send_control_command.reset_mock()
                    self.assertTrue(mod.disconnect_remote_device("1"))
                    self.assertEqual(mod.send_control_command.called, expected)

                    self.vhci.ports[1] = ("127.0.0.1", "1-1")
                    self.vhci.write()
                    mod.send_control_command.reset_mock()
                    g = mod.ClientSleepGuard(log=self.log)
                    with mock.patch.object(g, "release_inhibitor"):
                        g.on_prepare_sleep()
                    self.assertEqual(mod.send_control_command.called, expected)

                g = mod.ClientSleepGuard(log=self.log)
                results = iter([(False, "busy"), (True, "ok")])
                with mock.patch.object(mod, "tcp_reachable", return_value=True), \
                     mock.patch.object(mod, "attach_remote_device", side_effect=lambda *a, **k: next(results)), \
                     mock.patch.object(mod, "GUARD_FORCE_REBIND_AFTER", 0), \
                     mock.patch.object(g, "force_rebind") as rebind:
                    g.restore_loop(mod.threading.Event(), max_delay=0.01)
                self.assertEqual(rebind.called, expected)

    def test_remote_list_through_local_tunnel_shows_the_remote_server(self):
        mod = self.mod
        own = {"devices": [{"busid": "9-9", "product": "Own device"}]}
        for target, expected in (("127.0.0.1:13240", False), ("localhost:13240", False), ("127.0.0.1", True)):
            with self.subTest(target=target), \
                 mock.patch.object(mod, "send_control_command", return_value=own) as send, \
                 mock.patch.object(mod.shutil, "which", return_value="/usr/bin/usbip"), \
                 mock.patch.object(mod, "run_cmd", return_value="  1-8: Remote mouse (258a:0029)"), \
                 mock.patch("builtins.print"):
                found = mod.list_remote_devices(target)
                self.assertEqual(send.called, expected)
                self.assertEqual(any("9-9" in d for d in found), expected)
                self.assertEqual(any("Remote mouse" in d for d in found), not expected)

    def test_signal_parsing_checks_logind_sender(self):
        mod = self.mod
        g = mod.ClientSleepGuard(log=self.log)
        g.logind_owner = ":1.5"
        line = json.dumps({"type": "signal", "sender": ":1.5", "path": "/org/freedesktop/login1",
                           "interface": "org.freedesktop.login1.Manager", "member": "PrepareForSleep",
                           "payload": {"type": "b", "data": [True]}})
        self.assertIs(g.parse_signal(line), True)
        with mock.patch.object(g, "refresh_logind_owner", return_value=":1.5"):
            self.assertIsNone(g.parse_signal(line.replace(":1.5", ":1.99")))
        self.assertIsNone(g.parse_signal("not json"))
        self.assertIs(g.parse_signal(line.replace("true", "false")), False)

    def test_suspend_detaches_verifies_and_records_state(self):
        mod = self.mod
        self.vhci.ports[0] = ("192.0.2.50", "1-1.4")
        self.vhci.write()
        g = mod.ClientSleepGuard(log=self.log)
        with mock.patch.object(g, "release_inhibitor") as rel:
            g.on_prepare_sleep()
        rel.assert_called_once()
        self.assertIsNone(self.vhci.ports[0])
        self.assertEqual(mod.load_client_state(), [{"ip": "192.0.2.50", "busid": "1-1.4"}])
        self.assertTrue(any("Ready for sleep" in m for _, m in self.logs), self.logs)
        mod.send_control_command.assert_any_call("192.0.2.50", "UNBIND 1-1.4", timeout=mock.ANY)

    def test_suspend_reports_port_not_released(self):
        mod = self.mod
        self.vhci.ports[1] = ("192.0.2.50", "1-1.4")
        self.vhci.stuck = {1}
        self.vhci.write()
        with mock.patch.object(mod, "GUARD_SLEEP_BUDGET", 0.8):
            g = mod.ClientSleepGuard(log=self.log)
            with mock.patch.object(g, "release_inhibitor") as rel:
                g.on_prepare_sleep()
        rel.assert_called_once()
        self.assertTrue(any(l == "error" and "NOT released" in m for l, m in self.logs), self.logs)
        self.assertFalse(any("Ready for sleep" in m for _, m in self.logs))

    def test_aborted_suspend_restores_and_skips_duplicates(self):
        mod = self.mod
        self.vhci.ports[0] = ("192.0.2.50", "1-1.4")
        self.vhci.write()
        g = mod.ClientSleepGuard(log=self.log)
        with mock.patch.object(g, "release_inhibitor"), mock.patch.object(g, "take_inhibitor") as take:
            g.on_prepare_sleep()
            g.on_resume()        # sleep aborted: PrepareForSleep(false) right away
            g.restore_thread.join(10)
        take.assert_called_once()
        self.assertEqual(mod.load_client_state(), [])
        self.assertEqual(self.vhci.ports[0], ("192.0.2.50", "1-1.4"))
        self.assertTrue(any("Restored 192.0.2.50/1-1.4" in m for _, m in self.logs), self.logs)
        # A second restore with the device already attached does not attach it twice
        mod.save_client_state([{"ip": "192.0.2.50", "busid": "1-1.4"}])
        g.restore_loop(mod.threading.Event())
        self.assertEqual(len(self.vhci.attach_calls()), 1)
        self.assertEqual(mod.load_client_state(), [])

    def test_restore_waits_for_server_and_forces_rebind(self):
        mod = self.mod
        mod.save_client_state([{"ip": "192.0.2.50", "busid": "1-1.4"}])
        reach = iter([False, False, True, True, True])
        results = iter([(False, "attach failed: busy"), (True, "verified on vhci port 0")])
        g = mod.ClientSleepGuard(log=self.log)
        with mock.patch.object(mod, "tcp_reachable", side_effect=lambda *a, **k: next(reach)), \
             mock.patch.object(mod, "attach_remote_device", side_effect=lambda *a, **k: next(results)), \
             mock.patch.object(mod, "GUARD_FORCE_REBIND_AFTER", 0), \
             mock.patch.object(g, "force_rebind") as rebind:
            g.restore_loop(mod.threading.Event(), max_delay=0.01)
        rebind.assert_called_once_with("192.0.2.50", "1-1.4")
        self.assertEqual(mod.load_client_state(), [])

    def test_restore_gives_up_and_logs(self):
        mod = self.mod
        mod.save_client_state([{"ip": "192.0.2.50", "busid": "1-1.4"}])
        g = mod.ClientSleepGuard(log=self.log)
        with mock.patch.object(mod, "tcp_reachable", return_value=False):
            g.restore_loop(mod.threading.Event(), window=0.05, max_delay=0.01)
        self.assertTrue(any(l == "error" and "never reachable" in m for l, m in self.logs), self.logs)
        self.assertEqual(mod.load_client_state(), [])

    def test_custom_tcp_port_survives_suspend_and_resume(self):
        mod = self.mod
        self.vhci.ports[0] = ("192.0.2.50", "1-1.4")
        self.vhci.write()
        custom = self.vhci.usbip_port_output().replace(":3240/", ":13240/")
        g = mod.ClientSleepGuard(log=self.log)
        with mock.patch.object(self.vhci, "usbip_port_output", return_value=custom), \
             mock.patch.object(g, "release_inhibitor"):
            g.on_prepare_sleep()
        saved = {"ip": "192.0.2.50", "busid": "1-1.4", "tcp_port": 13240}
        self.assertEqual(mod.load_client_state(), [saved])
        with mock.patch.object(mod, "tcp_reachable", return_value=True) as reach, \
             mock.patch.object(mod, "attach_remote_device", return_value=(True, "ok")) as attach:
            g.restore_loop(mod.threading.Event(), max_delay=0.01)
        self.assertEqual(reach.call_args.args[:2], ("192.0.2.50", 13240))
        self.assertEqual(attach.call_args.kwargs["tcp_port"], 13240)
        self.assertEqual(mod.load_client_state(), [])

    def test_pending_restore_keeps_servers_on_different_ports_apart(self):
        mod = self.mod
        default = {"ip": "192.0.2.50", "busid": "1-1.4"}
        custom = dict(default, tcp_port=13240)
        mod.save_client_state([default, custom, dict(default, tcp_port=3240), dict(default, tcp_port="bad")])
        self.assertEqual(mod.load_client_state(), [default, custom])
        self.vhci.ports[2] = ("192.0.2.50", "1-1.4")
        self.vhci.write()
        with mock.patch("builtins.print"):
            self.assertTrue(mod.disconnect_remote_device("2"))
        self.assertEqual(mod.load_client_state(), [custom])

    def test_manual_disconnect_cancels_pending_restore(self):
        mod = self.mod
        mod.save_client_state([{"ip": "192.0.2.50", "busid": "1-1.4"}, {"ip": "192.0.2.50", "busid": "1-2"}])
        with mock.patch("builtins.print"):
            self.assertTrue(mod.disconnect_remote_device("1-1.4"))
        self.assertEqual(mod.load_client_state(), [{"ip": "192.0.2.50", "busid": "1-2"}])

    def test_connect_verifies_and_rejects_duplicate(self):
        mod = self.mod
        with mock.patch("builtins.print"):
            self.assertTrue(mod.connect_remote_device("192.0.2.50", "1-1.4"))
            self.assertTrue(mod.connect_remote_device("192.0.2.50", "1-1.4"))
        self.assertEqual(len(self.vhci.attach_calls()), 1)
        mod.start_client_presence.assert_called_once_with()

    def test_connect_fails_when_port_never_appears(self):
        mod = self.mod
        real = self.vhci.run

        def no_port(cmd, timeout):
            if cmd[1:2] == ["attach"]:
                self.vhci.calls.append(list(cmd))
                return 0, "", ""
            return real(cmd, timeout)

        with mock.patch.object(mod, "run_bounded", side_effect=no_port):
            ok, msg = mod.attach_remote_device("192.0.2.50", "1-1.4", verify_timeout=0.3)
        self.assertFalse(ok)
        self.assertIn("no vhci port", msg)

    def test_client_lock_excludes_threads_and_times_out(self):
        mod = self.mod
        with mod.client_lock(timeout=1) as first:
            self.assertTrue(first)
            got = []
            t = mod.threading.Thread(target=lambda: got.append(mod.client_lock(timeout=0.2).__enter__()))
            t.start()
            t.join()
            self.assertEqual(got, [False])
        with mod.client_lock(timeout=0.2) as again:
            self.assertTrue(again)

    def test_run_bounded_does_not_block(self):
        import time as _t
        for p in self.patches:
            p.stop()
        self.patches = []
        t0 = _t.monotonic()
        rc, _, err = self.mod.run_bounded(["sleep", "5"], timeout=0.3)
        self.assertIsNone(rc)
        self.assertIn("timed out", err)
        self.assertLess(_t.monotonic() - t0, 2)

    def test_guard_units(self):
        units = self.mod._guard_units()
        hook = units["usbanywhere-client-sleep.service"]
        self.assertIn("Before=sleep.target", hook)
        self.assertIn("WantedBy=sleep.target", hook)
        self.assertIn("client-sleep-hook pre", hook)
        self.assertIn("client-guard run", units["usbanywhere-client-guard.service"])

    def test_guard_lock_prevents_second_instance(self):
        import fcntl
        mod = self.mod
        os.makedirs(mod.CLIENT_RUN_DIR, exist_ok=True)
        with open(os.path.join(mod.CLIENT_RUN_DIR, "guard.lock"), "w", encoding="utf-8") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            g = mod.ClientSleepGuard(log=self.log)
            self.assertFalse(g.run())
        self.assertTrue(any(l == "error" and "Another client guard" in m for l, m in self.logs), self.logs)

    def test_dashboard_guard_waits_for_new_inhibitor_pid(self):
        mod = self.mod
        fake_proc = mock.Mock()
        fake_proc.poll.return_value = None
        fake_proc.stdin = mock.Mock()
        pids_seq = iter([{100}, {100}, {100, 200}])
        with mock.patch.object(mod.subprocess, "Popen", return_value=fake_proc), \
             mock.patch.object(mod.ClientSleepGuard, "inhibitor_pids", side_effect=lambda: next(pids_seq)), \
             mock.patch.object(mod.time, "sleep"):
            dg = mod.DashboardGuard()
            self.assertTrue(dg.start())
            self.assertTrue(dg.stop())
        fake_proc.stdin.close.assert_called_once()

    def test_dashboard_guard_menu_switches_modes_and_stops_on_exit(self):
        mod = self.mod
        answers = iter(["g", "1", "", "g", "2", "", "g", "0", "", "q"])
        temp = mock.Mock()
        temp.active.return_value = False
        temp.start.return_value = True
        temp.stop.return_value = True
        with mock.patch("builtins.input", side_effect=lambda prompt="": next(answers)), \
             mock.patch.object(mod.os, "system"), \
             mock.patch.object(mod, "DashboardGuard", return_value=temp), \
             mock.patch.object(mod, "get_service_status", return_value={
                 "os": "Linux", "service_manager": "systemd", "running": False, "port_active": False}), \
             mock.patch.object(mod, "get_lan_ip", return_value="192.0.2.10"), \
             mock.patch.object(mod, "get_attached_ports", return_value=([], None)), \
             mock.patch.object(mod, "run_cmd", return_value="inactive"), \
             mock.patch.object(mod, "SYSTEMD_UNIT_DIR", self.tmp.name), \
             mock.patch.object(mod, "manage_client_guard", return_value=True) as mg:
            mod.render_dashboard("client")
        temp.start.assert_called_once()
        mg.assert_called_once_with("install")
        self.assertGreaterEqual(temp.stop.call_count, 2)

    def test_bind_address_validation_and_resolution(self):
        mod = _load_ctl_module()
        self.assertTrue(mod.is_valid_bind_address(""))
        self.assertTrue(mod.is_valid_bind_address("0.0.0.0"))
        self.assertTrue(mod.is_valid_bind_address("100.64.0.5"))
        self.assertTrue(mod.is_valid_bind_address("::1"))
        self.assertFalse(mod.is_valid_bind_address("not-an-ip"))
        self.assertEqual(mod.resolve_bind_address({"bind_address": ""}), "0.0.0.0")
        self.assertEqual(mod.resolve_bind_address({"bind_address": "100.64.0.5"}), "100.64.0.5")
        self.assertEqual(mod.resolve_bind_address({"bind_address": "bad-ip"}), "0.0.0.0")

    def test_disable_usb_autosuspend_and_xpad_detection(self):
        import tempfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as tmp:
            dev_dir = os.path.join(tmp, "1-2")
            power_dir = os.path.join(dev_dir, "power")
            os.makedirs(power_dir)
            ctrl_file = os.path.join(power_dir, "control")
            auto_file = os.path.join(power_dir, "autosuspend")
            with open(ctrl_file, "w", encoding="utf-8") as f:
                f.write("auto\n")
            with open(auto_file, "w", encoding="utf-8") as f:
                f.write("2\n")

            self.assertTrue(mod._disable_usb_autosuspend("1-2", sysfs_root=tmp))
            with open(ctrl_file, "r", encoding="utf-8") as f:
                self.assertEqual(f.read().strip(), "on")
            with open(auto_file, "r", encoding="utf-8") as f:
                self.assertEqual(f.read().strip(), "-1")
            self.assertFalse(mod._disable_usb_autosuspend("../etc", sysfs_root=tmp))

    def test_share_device_linux_disables_autosuspend_and_supports_reset(self):
        mod = _load_ctl_module()
        with mock.patch.object(mod.os.path, "exists", return_value=True), \
             mock.patch.object(mod, "_wait_udev_settle"), \
             mock.patch.object(mod, "load_policy", return_value=dict(mod.DEFAULT_POLICY)), \
             mock.patch.object(mod, "_reset_usb_device_linux", return_value=True) as reset_mock, \
             mock.patch.object(mod, "_disable_usb_autosuspend", return_value=True) as auto_mock, \
             mock.patch.object(mod, "_get_usbip_host_status", side_effect=[0, 1]), \
             mock.patch.object(mod.subprocess, "run", return_value=mock.Mock(returncode=0, stdout="", stderr="")), \
             mock.patch.object(mod.time, "sleep"):
            ok = mod._share_device_linux("1-1.3", "/usr/sbin/usbip", reset_device=True)
        self.assertTrue(ok)
        reset_mock.assert_called_once_with("1-1.3")
        self.assertEqual(auto_mock.call_count, 2)

    def test_list_policy_doctor_json_outputs(self):
        for cmd in (["list", "--json"], ["policy", "--json"], ["doctor", "--json"]):
            res = subprocess.run([sys.executable, SCRIPT_PATH, *cmd],
                                 capture_output=True, text=True, encoding="utf-8", timeout=120)
            self.assertEqual(res.returncode, 0, f"{cmd} failed: {res.stderr}")
            data = json.loads(res.stdout)
            self.assertIsInstance(data, dict)

    def test_control_bind_reset_flag_forwards_to_share_device(self):
        mod = _load_ctl_module()
        sock = mock.Mock()
        sock.recv.return_value = b"BIND 1-4 RESET\n"
        with mock.patch.object(mod, "load_policy", return_value=dict(mod.DEFAULT_POLICY)), \
             mock.patch.object(mod, "is_device_export_allowed", return_value=(True, "")), \
             mock.patch.object(mod, "share_device", return_value=True) as share_mock:
            mod.handle_control_client(sock, ("127.0.0.1", 55555))
        share_mock.assert_called_once_with("1-4", reset_device=True, by_owner=False)

    def test_pairing_manager_and_ua2_token(self):
        mod = _load_ctl_module()
        mgr = mod.PairingManager(ttl_seconds=60, max_attempts=5)
        code, ttl = mgr.create_pairing_code()
        self.assertEqual(len(code), 6)
        self.assertEqual(ttl, 60)

        ok_bad, _, _ = mgr.verify_pairing_code("000000" if code != "000000" else "111111")
        self.assertFalse(ok_bad)

        ok, tok, _ = mgr.verify_pairing_code(code)
        self.assertTrue(ok)
        self.assertEqual(len(tok), 32)

        # Replay fails
        ok_replay, _, _ = mgr.verify_pairing_code(code)
        self.assertFalse(ok_replay)

        ua2 = mod.build_ua2_token("203.0.113.10", 3240, "LabHost", 3243, "123456", "deadbeef")
        self.assertTrue(ua2.startswith("UA2:"))

    def test_pairing_lockout_after_five_failures(self):
        mod = _load_ctl_module()
        mgr = mod.PairingManager(ttl_seconds=60, max_attempts=5)
        code, _ = mgr.create_pairing_code()
        wrong = "999999" if code != "999999" else "888888"
        for _ in range(5):
            ok, _, _ = mgr.verify_pairing_code(wrong)
            self.assertFalse(ok)
        ok_locked, _, msg = mgr.verify_pairing_code(code)
        self.assertFalse(ok_locked)
        self.assertIn("Locked", msg)

    def test_control_pair_command_and_systemd_dropin(self):
        mod = _load_ctl_module()
        dropin = mod.build_usbipd_systemd_dropin("192.0.2.10")
        self.assertIn("192.0.2.10", dropin)

        code, _ = mod._PAIRING_MGR.create_pairing_code()
        sock = mock.Mock()
        sock.recv.return_value = f"PAIR {code}\n".encode("utf-8")
        with mock.patch.object(mod, "load_policy", return_value=dict(mod.DEFAULT_POLICY)), \
             mock.patch.object(mod, "save_policy") as save_mock, \
             mock.patch.object(mod, "ensure_tls_cert", return_value=("", "", "abcd1234")):
            mod.handle_control_client(sock, ("127.0.0.1", 55556))
        save_mock.assert_called_once()
        sent = json.loads(sock.sendall.call_args[0][0].decode("utf-8"))
        self.assertEqual(sent["status"], "OK")
        self.assertEqual(sent["tls_fingerprint"], "abcd1234")

    def test_apply_usbipd_systemd_dropin_writes_and_removes(self):
        import tempfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as tmp:
            dropin_dir = os.path.join(tmp, "usbipd.service.d")
            target = os.path.join(dropin_dir, "override.conf")
            self.assertEqual(mod.apply_usbipd_systemd_dropin("192.0.2.10", dropin_dir=dropin_dir, reload_systemd=False), "written")
            with open(target, "r", encoding="utf-8") as f:
                self.assertIn("192.0.2.10", f.read())
            self.assertEqual(mod.apply_usbipd_systemd_dropin("192.0.2.10", dropin_dir=dropin_dir, reload_systemd=False), "unchanged")
            self.assertEqual(mod.apply_usbipd_systemd_dropin("", dropin_dir=dropin_dir, reload_systemd=False), "removed")
            self.assertFalse(os.path.exists(target))
            self.assertEqual(mod.apply_usbipd_systemd_dropin("0.0.0.0", dropin_dir=dropin_dir, reload_systemd=False), "unchanged")

    def test_export_diagnostics_bundle_creates_zip_and_redacts_token(self):
        import tempfile
        import zipfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as tmpdir:
            out_zip = os.path.join(tmpdir, "diag.zip")
            with mock.patch.object(mod, "load_policy", return_value={"control_token": "TOP_SECRET_123", "protect_hid": True}), \
                 mock.patch.object(mod, "collect_doctor_report", return_value={"os": "Linux", "healthy": True}), \
                 mock.patch.object(mod, "IS_LINUX", False), \
                 mock.patch.object(mod, "IS_MACOS", False):
                zip_path, entries = mod.export_diagnostics_bundle(out_zip)
            self.assertEqual(zip_path, os.path.abspath(out_zip))
            self.assertIn("summary.json", entries)
            self.assertIn("policy_redacted.json", entries)
            self.assertIn("hardware_fingerprint.json", entries)
            with zipfile.ZipFile(zip_path, "r") as zf:
                pol_raw = zf.read("policy_redacted.json").decode("utf-8")
                self.assertNotIn("TOP_SECRET_123", pol_raw)
                self.assertIn("<redacted>", pol_raw)

    def test_no_prebind_reset_and_fingerprint_and_serial_sysfs(self):
        import json
        import tempfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as tmpdir:
            dev_ch340 = os.path.join(tmpdir, "1-1")
            dev_steam = os.path.join(tmpdir, "1-2")
            os.makedirs(dev_ch340)
            os.makedirs(dev_steam)
            for name, val in [
                ("idVendor", "1a86"),
                ("idProduct", "7523"),
                ("bcdDevice", "0264"),
                ("bDeviceClass", "ff"),
                ("manufacturer", "QinHeng"),
                ("product", "CH340 Laser"),
                ("serial", "SN-LASER-01"),
            ]:
                with open(os.path.join(dev_ch340, name), "w", encoding="utf-8") as f:
                    f.write(val)
            with open(os.path.join(dev_steam, "idVendor"), "w", encoding="utf-8") as f:
                f.write("28de")
            with open(os.path.join(dev_steam, "idProduct"), "w", encoding="utf-8") as f:
                f.write("1142")

            self.assertTrue(mod._is_no_prebind_reset_device("1-1", sysfs_root=tmpdir))
            self.assertFalse(mod._is_no_prebind_reset_device("1-2", sysfs_root=tmpdir))

            names = mod.collect_descriptor_names(sysfs_root=tmpdir)
            self.assertEqual(names["1-1"]["serial"], "SN-LASER-01")

            fp = mod.collect_hardware_fingerprint(sysfs_root=tmpdir)
            raw_json = json.dumps(fp)
            self.assertNotIn("SN-LASER-01", raw_json)
            self.assertEqual(fp["devices"][0]["vid_pid"], "1a86:7523")
            self.assertTrue(fp["devices"][0]["no_prebind_reset"])
            self.assertTrue(fp["devices"][0]["has_serial"])

    def test_restore_linux_usb_drivers_unbinds_and_reprobes_unbound_interfaces(self):
        import tempfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as tmpdir:
            sysfs_root = os.path.join(tmpdir, "devices")
            usbip_root = os.path.join(tmpdir, "usbip-host")
            probe_file = os.path.join(tmpdir, "drivers_probe")
            os.makedirs(os.path.join(sysfs_root, "1-1:1.0"))
            os.makedirs(os.path.join(sysfs_root, "1-1:1.1", "driver"))
            os.makedirs(os.path.join(usbip_root, "1-1"))
            unbind_file = os.path.join(usbip_root, "unbind")

            reprobed = mod._restore_linux_usb_drivers(
                "1-1",
                sysfs_root=sysfs_root,
                usbip_driver_root=usbip_root,
                drivers_probe_path=probe_file,
            )
            self.assertEqual(reprobed, ["1-1:1.0"])
            with open(unbind_file, "r", encoding="utf-8") as f:
                self.assertEqual(f.read(), "1-1")
            with open(probe_file, "r", encoding="utf-8") as f:
                self.assertEqual(f.read(), "1-1:1.0")

    def test_control_rate_limiter_and_idle_release_tracker(self):
        limiter = self.mod.ControlRateLimiter(max_failures=5, failure_window=60.0, lockout_seconds=300.0, burst_limit=30, burst_window=10.0)
        remote_ip = "192.0.2.50"

        for _ in range(30):
            self.assertTrue(limiter.allow_request(remote_ip, now=100.0))
        self.assertFalse(limiter.allow_request(remote_ip, now=100.0))

        for i in range(4):
            locked, _ = limiter.record_auth_failure(remote_ip, now=200.0 + i)
            self.assertFalse(locked)
        locked, retry = limiter.record_auth_failure(remote_ip, now=204.0)
        self.assertTrue(locked)
        self.assertEqual(retry, 300)
        self.assertTrue(limiter.is_locked_out(remote_ip, now=250.0)[0])
        self.assertFalse(limiter.is_locked_out("127.0.0.1", now=250.0)[0])

        limiter.record_auth_success(remote_ip)
        self.assertFalse(limiter.is_locked_out(remote_ip, now=250.0)[0])

        tracker = self.mod.IdleReleaseTracker(idle_seconds=60.0)
        self.assertFalse(tracker.observe("1-2", 1, now=10.0))
        self.assertFalse(tracker.observe("1-2", 1, now=69.0))
        self.assertFalse(tracker.observe("1-2", 2, now=70.0))
        self.assertFalse(tracker.observe("1-2", 1, now=71.0))
        self.assertTrue(tracker.observe("1-2", 1, now=131.0))



    def test_multi_user_policy_nicknames_and_occupancy(self):
        mod = _load_ctl_module()
        self.assertEqual("CAD Key #1", mod.sanitize_label("  CAD\r\nKey\t#1  "))
        self.assertEqual("0529:0001:sn01", mod.build_device_nickname_key("0529:0001", "SN01", "1-1"))
        self.assertEqual("bus:1-1", mod.build_device_nickname_key("0529:0001", "6&123&0&1", "1-1"))
        pol = {"device_nicknames": {"0529:0001:sn01": "License A", "bus:1-1": "Fallback B", "0529:0001": "Generic C"}}
        self.assertEqual("License A", mod.resolve_device_nickname(pol, "0529:0001", "SN01", "1-1"))
        self.assertEqual("Fallback B", mod.resolve_device_nickname(pol, "0529:0001", "", "1-1"))
        self.assertEqual("Generic C", mod.resolve_device_nickname(pol, "0529:0001", "", "2-2"))
        tracker = mod.DeviceOccupancyTracker()
        tracker.claim("1-1", "WS-A", "198.51.100.10")
        created, entry, _ = tracker.create_release_request("1-1", "License A", "WS-B", "198.51.100.20")
        self.assertTrue(created)
        polled = tracker.poll_requests("WS-A", "198.51.100.10")
        self.assertEqual(1, len(polled))
        self.assertEqual(entry["request_id"], polled[0]["request_id"])
        found, updated = tracker.respond_release(entry["request_id"], True)
        self.assertTrue(found)
        self.assertEqual("accepted", updated["state"])
        tracker.release("1-1")
        self.assertEqual({}, tracker.snapshot())

    def test_custom_port_parsing_and_systemd_dropin(self):
        mod = _load_ctl_module()
        self.assertEqual(mod.parse_host_port("198.51.100.10"), ("198.51.100.10", 3240))
        self.assertEqual(mod.parse_host_port("198.51.100.10:8000"), ("198.51.100.10", 8000))
        self.assertEqual(mod.parse_host_port("host.local:9001"), ("host.local", 9001))
        self.assertEqual(mod.parse_host_port("[2001:db8::1]:8000"), ("2001:db8::1", 8000))
        self.assertEqual(mod.parse_host_port("[::1]"), ("::1", 3240))
        self.assertIsNone(mod.parse_host_port("198.51.100.10:0"))
        self.assertIsNone(mod.parse_host_port("198.51.100.10:99999"))
        self.assertIsNone(mod.parse_host_port("-evil:8000"))
        self.assertEqual(mod.format_host_port("198.51.100.10", 3240), "198.51.100.10")
        self.assertEqual(mod.format_host_port("198.51.100.10", 8000), "198.51.100.10:8000")
        self.assertEqual(mod.format_host_port("2001:db8::1", 8000), "[2001:db8::1]:8000")
        self.assertEqual(mod.resolve_usbip_port({"usbip_port": 8123}), 8123)
        self.assertEqual(mod.resolve_usbip_port({"usbip_port": 99999}), 3240)
        self.assertIsNone(mod.build_usbipd_systemd_dropin("", usbip_port=3240))
        port_dropin = mod.build_usbipd_systemd_dropin("", usbip_port=8000)
        self.assertIn("--tcp-port 8000", port_dropin)
        self.assertNotIn("BIND_ADDRESS", port_dropin)
        both_dropin = mod.build_usbipd_systemd_dropin("192.0.2.10", usbip_port=8000)
        self.assertIn("--tcp-port 8000", both_dropin)
        self.assertIn("192.0.2.10", both_dropin)

    def _control(self, mod, line, ip):
        """Send one command to the control handler as if it came from 'ip'."""
        sock = mock.MagicMock()
        sock.recv.return_value = (line + "\n").encode("utf-8")
        mod.handle_control_client(sock, (ip, 40000))
        return json.loads(sock.sendall.call_args[0][0].decode("utf-8"))

    def _shared_device(self, mod, folder):
        """Fake usbip-host device plus isolated state: returns a dict whose 'st' is its kernel status."""
        dev = {"st": None}
        def share(busid, reset_device=False, by_owner=True):
            dev["st"] = 1
            return True
        mod._SESSIONS = mod.DeviceSessionRegistry(os.path.join(folder, "run", "sessions.json"))
        for name, value in (
            ("_get_usbip_host_status", lambda busid: dev["st"]),
            ("is_device_export_allowed", lambda busid, *a, **k: (True, "")),
            ("load_policy", lambda *a, **k: mod.DEFAULT_POLICY.copy()),
            ("share_device", share),
            ("is_root", lambda: True),
        ):
            p = mock.patch.object(mod, name, value)
            p.start()
            self.addCleanup(p.stop)
        return dev

    def test_owner_unshare_keeps_the_same_client_away_until_shared_again(self):
        import tempfile
        mod = _load_ctl_module()
        real_share = mod.share_device
        a, b = "198.51.100.10", "198.51.100.11"
        with tempfile.TemporaryDirectory() as td, mock.patch.object(mod, "_CONTROL_RATE_LIMITER", mod.ControlRateLimiter()):
            dev = self._shared_device(mod, td)
            self.assertEqual(self._control(mod, "BIND 1-8", a)["status"], "OK")
            dev["st"] = 2
            # The owner's command is another process: it only shares the state file with the daemon.
            owner = mod.DeviceSessionRegistry(mod._SESSIONS._state_file)
            with mock.patch.object(mod, "_SESSIONS", owner), \
                 mock.patch.object(mod, "_unshare_device_now", return_value=True):
                mod.unshare_device("1-8")
            dev["st"] = None
            denied = self._control(mod, "BIND 1-8", a)
            self.assertEqual((denied["status"], denied["reason"]), ("DENIED", "disconnected_by_owner"))
            self.assertEqual(self._control(mod, "BIND 1-9", a)["status"], "OK")
            with mock.patch.object(mod, "_SESSIONS", owner), \
                 mock.patch.object(mod, "IS_LINUX", False), mock.patch.object(mod, "IS_MACOS", False):
                real_share("1-8")
            self.assertEqual(self._control(mod, "BIND 1-8", a)["status"], "OK")
            # Another client taking the device also lifts it.
            dev["st"] = 2
            owner.stopped_by_owner("1-8")
            dev["st"] = None
            self.assertEqual(self._control(mod, "BIND 1-8", b)["status"], "OK")
            self.assertFalse(mod._SESSIONS.is_blocked("1-8", a))

    def test_remote_release_and_idle_devices_never_block_a_client(self):
        import tempfile
        mod = _load_ctl_module()
        with tempfile.TemporaryDirectory() as td, \
             mock.patch.object(mod, "_unshare_device_now", return_value=True) as release:
            dev = self._shared_device(mod, td)
            for status, by_owner, holder, blocked in (
                (2, False, "198.51.100.10", False),
                (1, True, "198.51.100.10", False),
                (2, True, "127.0.0.1", False),
                (2, True, "::ffff:198.51.100.10", True),
            ):
                with self.subTest(status=status, by_owner=by_owner, holder=holder):
                    mod._SESSIONS.set_holder("1-8", holder)
                    dev["st"] = status
                    mod.unshare_device("1-8", by_owner=by_owner)
                    self.assertEqual(mod._SESSIONS.is_blocked("1-8", holder), blocked)
            # The device could not be released: its client keeps using it as before.
            release.return_value = False
            mod._SESSIONS.set_holder("1-8", "198.51.100.11")
            self.assertFalse(mod.unshare_device("1-8"))
            self.assertFalse(mod._SESSIONS.is_blocked("1-8", "198.51.100.11"))
            self.assertEqual(mod._SESSIONS._load()["holders"]["1-8"], "198.51.100.11")

    def test_client_presence_greets_each_server_until_nothing_is_attached(self):
        import tempfile
        mod = _load_ctl_module()
        used, free = mod.VHCI_ST_USED, {0: {"status": 4, "local_busid": ""}}
        busy = {0: {"status": used, "local_busid": "1-1"}}
        entries = [
            {"ip": "198.51.100.10", "busid": "1-1", "tcp_port": 3240, "state": used},
            {"ip": "198.51.100.10", "busid": "1-2", "tcp_port": 3240, "state": used},
            {"ip": "127.0.0.1", "busid": "1-3", "tcp_port": 13240, "state": used},
            {"ip": "198.51.100.20", "busid": "1-4", "tcp_port": 3240, "state": mod.VHCI_ST_ERROR},
        ]
        fcntl = mock.Mock(LOCK_EX=2, LOCK_NB=4)
        with tempfile.TemporaryDirectory() as td, \
             mock.patch.dict(sys.modules, {"fcntl": fcntl}), \
             mock.patch.object(mod, "CLIENT_RUN_DIR", td), \
             mock.patch.object(mod, "PRESENCE_LOCK_FILE", os.path.join(td, "presence.lock")), \
             mock.patch.object(mod, "read_vhci_status", side_effect=[busy, busy, free]), \
             mock.patch.object(mod, "read_client_ports", side_effect=[(entries, None), ([], "busy")]), \
             mock.patch.object(mod, "send_control_command") as send, \
             mock.patch.object(mod.time, "sleep"):
            self.assertTrue(mod.run_client_presence())
        # Once per server, not through the tunnel, and a failed listing does not silence it.
        self.assertEqual([c.args[0] for c in send.call_args_list], ["198.51.100.10"] * 2)
        self.assertTrue(send.call_args.args[1].startswith("POLL_REQUESTS"))

    def test_a_client_cannot_take_or_release_a_device_in_use_by_another(self):
        import tempfile
        mod = _load_ctl_module()
        a, b = "198.51.100.10", "198.51.100.11"
        with tempfile.TemporaryDirectory() as td, \
             mock.patch.object(mod, "_CONTROL_RATE_LIMITER", mod.ControlRateLimiter()), \
             mock.patch.object(mod, "unshare_device", return_value=True) as unshare, \
             mock.patch.object(mod.time, "sleep"):
            dev = self._shared_device(mod, td)
            self._control(mod, "BIND 1-8", a)
            dev["st"] = 2
            self._control(mod, "POLL_REQUESTS pc-a", a)
            with mock.patch.object(mod, "_is_used_by_another_client",
                                   side_effect=lambda bus, ip, wait=0.0, only_alive=False, f=mod._is_used_by_another_client: f(bus, ip, 0.0, only_alive)):
                busy = self._control(mod, "BIND 1-8", b)
                self.assertEqual((busy["status"], busy["reason"]), ("DENIED", "device_busy"))
                self.assertEqual(self._control(mod, "UNBIND 1-8", b)["status"], "DENIED")
                self.assertEqual(self._control(mod, "CLAIM 1-8 pc-a", a)["status"], "OK")
                self.assertEqual(self._control(mod, "CLAIM 1-8 pc-b", b)["reason"], "device_busy")
                self.assertEqual(self._control(mod, "RELEASE 1-8", b)["status"], "DENIED")
                self.assertEqual(mod._OCCUPANCY.snapshot()["1-8"]["holder_name"], "pc-a")
                unshare.assert_not_called()
                self.assertEqual(dev["st"], 2)
                # The same client coming back after a network cut is still welcome.
                self.assertEqual(self._control(mod, "BIND 1-8", a)["status"], "OK")
                dev["st"] = 2
                # A client that vanished does not keep the device.
                mod._SESSIONS._last_seen.clear()
                self.assertEqual(self._control(mod, "BIND 1-8", b)["status"], "OK")
                dev["st"] = 2
                self.assertEqual(self._control(mod, "UNBIND 1-8", b)["status"], "OK")
                unshare.assert_called_once_with("1-8", by_owner=False)
                self.assertEqual(mod._SESSIONS._load()["holders"], {})


if __name__ == "__main__":
    unittest.main()
