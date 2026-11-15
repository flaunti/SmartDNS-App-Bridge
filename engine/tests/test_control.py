import json
import logging
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from control import RuntimeState, atomic_write, save_settings
from core import Config, VERSION


from fixtures import fixture_config


class StateTests(unittest.TestCase):
    def test_snapshot_and_recent_limit(self):
        with tempfile.TemporaryDirectory() as temp:
            path=Path(temp)/'logs/status.json'; state=RuntimeState(path,'8.8.8.8')
            state.set('running')
            for i in range(40):state.record('GATEWAY','chatgpt.com',i)
            state.write({'gateway':40},2)
            data=json.loads(path.read_text())
            self.assertEqual(data['state'],'running');self.assertEqual(data['counts']['gateway'],40)
            self.assertEqual(len(data['recent']),24);self.assertEqual(data['recent'][0]['pid'],39)
            self.assertEqual(data['active_connections'],2);self.assertEqual(data['version'],VERSION)

    def test_error_and_stopped_state(self):
        with tempfile.TemporaryDirectory() as temp:
            state=RuntimeState(Path(temp)/'status.json','8.8.8.8')
            state.set('error','Проверка ошибки'); data=state.write()
            self.assertEqual(data['message'],'Проверка ошибки')
            state.set('stopped');self.assertEqual(state.write()['state'],'stopped')

    def test_atomic_failure_keeps_previous_data(self):
        with tempfile.TemporaryDirectory() as temp:
            path=Path(temp)/'status.json';path.write_text('original')
            with patch('control.os.replace',side_effect=OSError('locked')):
                with self.assertRaises(OSError):atomic_write(path,b'new')
            self.assertEqual(path.read_text(),'original');self.assertEqual(len(list(Path(temp).iterdir())),1)


class SettingsTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.root=Path(self.temp.name)
        self.original={'gateway_ipv4':'8.8.8.8','processes':['ChatGPT.exe','codex.exe'],'listen_port':18888,'block_quic':True}
        (self.root/'config.json').write_text(json.dumps(self.original))
        (self.root/'domains.txt').write_text('# original\nchatgpt.com\nopenai.com\n')
        self.payload={'gateway_ipv4':'8.8.4.4','processes':['ChatGPT.exe'],'domains':['chatgpt.com','ws.openai.com'],'block_quic':False}
    def tearDown(self):self.temp.cleanup()

    def test_update_preserves_advanced_configuration(self):
        c=save_settings(self.root,self.payload)
        self.assertEqual(c.gateway,'8.8.4.4');self.assertEqual(c.port,18888);self.assertFalse(c.block_quic)
        self.assertEqual(c.domains,('chatgpt.com','ws.openai.com'))

    def test_bad_settings_do_not_mutate_either_file(self):
        before=[(self.root/p).read_bytes() for p in ['config.json','domains.txt']]
        self.payload['gateway_ipv4']='127.0.0.1'
        with self.assertRaises(ValueError):save_settings(self.root,self.payload)
        self.assertEqual([(self.root/p).read_bytes() for p in ['config.json','domains.txt']],before)

    def test_config_write_failure_rolls_back_domains(self):
        import control
        before=[(self.root/p).read_bytes() for p in ['config.json','domains.txt']]
        original=control.atomic_write
        def write(path,data):
            if path.name=='config.json':raise OSError('config locked')
            return original(path,data)
        with patch('control.atomic_write',side_effect=write):
            with self.assertRaises(OSError):save_settings(self.root,self.payload)
        self.assertEqual([(self.root/p).read_bytes() for p in ['config.json','domains.txt']],before)

    def test_unknown_settings_are_rejected(self):
        self.payload['extra']='bad'
        with self.assertRaises(ValueError):save_settings(self.root,self.payload)

    def test_launch_setting_round_trip_preserves_network_settings(self):
        for value in (True,False):
            self.payload['launch_chatgpt']=value
            saved=save_settings(self.root,self.payload)
            self.assertIs(saved.launch_chatgpt,value)
            self.assertIs(Config.load(self.root/'config.json').launch_chatgpt,value)
            self.assertEqual(saved.port,18888)

    def test_old_configuration_defaults_to_no_launch(self):
        self.assertFalse(Config.load(self.root/'config.json').launch_chatgpt)

    def test_older_gui_preserves_existing_launch_preference(self):
        self.payload['launch_chatgpt']=True;save_settings(self.root,self.payload)
        del self.payload['launch_chatgpt'];saved=save_settings(self.root,self.payload)
        self.assertTrue(saved.launch_chatgpt)

    def test_invalid_launch_setting_does_not_write_files(self):
        before=[(self.root/p).read_bytes() for p in ['config.json','domains.txt']]
        for invalid in ('true',1,None,[]):
            self.payload['launch_chatgpt']=invalid
            with self.assertRaisesRegex(ValueError,'launch_chatgpt'):save_settings(self.root,self.payload)
        self.assertEqual([(self.root/p).read_bytes() for p in ['config.json','domains.txt']],before)


class BackgroundTests(unittest.TestCase):
    def test_unelevated_start_retains_error_before_mutex_or_driver(self):
        import bridge
        from unittest.mock import Mock
        api=Mock();api.shell.IsUserAnAdmin.return_value=False
        config=fixture_config()
        with tempfile.TemporaryDirectory() as temp:
            old=list(bridge.LOG.handlers)
            for h in old:bridge.LOG.removeHandler(h)
            try:
                with patch('bridge.ROOT',Path(temp)),patch('bridge.sys.argv',['bridge.py','--background']),patch('bridge.Win32',return_value=api),patch('bridge.Config.load',return_value=config),patch('bridge.sys.stderr',None):
                    self.assertEqual(bridge.run(),1)
                api.kernel.CreateMutexW.assert_not_called()
                text=(Path(temp)/'logs/bridge.log').read_text()
                self.assertIn('Administrator privileges required',text)
            finally:
                for h in list(bridge.LOG.handlers):bridge.LOG.removeHandler(h);h.close()
                for h in old:bridge.LOG.addHandler(h)

    def test_windows_api_load_failure_is_logged_before_initialization(self):
        import bridge
        with tempfile.TemporaryDirectory() as temp:
            old=list(bridge.LOG.handlers)
            for h in old:bridge.LOG.removeHandler(h)
            try:
                with patch('bridge.ROOT',Path(temp)),patch('bridge.sys.argv',['bridge.py','--background']),patch('bridge.Win32',side_effect=OSError('Windows API unavailable')),patch('bridge.sys.stderr',None):
                    self.assertEqual(bridge.run(),1)
                self.assertIn('Windows API unavailable',(Path(temp)/'logs/bridge.log').read_text())
            finally:
                for h in list(bridge.LOG.handlers):bridge.LOG.removeHandler(h);h.close()
                for h in old:bridge.LOG.addHandler(h)

    def test_no_console_when_pythonw_has_no_stdout(self):
        import bridge
        with tempfile.TemporaryDirectory() as temp:
            old=list(bridge.LOG.handlers)
            for h in old:bridge.LOG.removeHandler(h)
            try:
                with patch('bridge.ROOT',Path(temp)),patch('bridge.sys.stdout',None):
                    bridge.setup_logging(True)
                    self.assertEqual(len(bridge.LOG.handlers),1)
                    self.assertIsInstance(bridge.LOG.handlers[0],logging.FileHandler)
                    bridge.LOG.warning('visible in desktop journal')
                    bridge.LOG.debug('connection reset detail')
                text=(Path(temp)/'logs/bridge.log').read_text()
                self.assertIn('visible in desktop journal',text);self.assertIn('connection reset detail',text)
            finally:
                for h in list(bridge.LOG.handlers):bridge.LOG.removeHandler(h);h.close()
                for h in old:bridge.LOG.addHandler(h)


class ErrorClassificationTests(unittest.TestCase):
    def make_bridge(self, root):
        import bridge
        from threading import Event,RLock,BoundedSemaphore
        from unittest.mock import Mock
        engine=object.__new__(bridge.Bridge)
        engine.c=fixture_config()
        engine.status=RuntimeState(root/'status.json',engine.c.gateway)
        engine.stop=Event();engine.lock=RLock();engine.sockets=set();engine.uplinks={}
        engine.capacity=BoundedSemaphore(1);engine.capacity.acquire()
        engine.count={k:0 for k in ('gateway','direct','errors','resets','canceled')}
        return engine

    def test_cancel_before_hello_is_not_a_connect_failure(self):
        import bridge
        from unittest.mock import Mock
        with tempfile.TemporaryDirectory() as temp:
            engine=self.make_bridge(Path(temp));client=Mock()
            engine.read_hello=Mock(side_effect=ConnectionResetError('client canceled'))
            session=bridge.Session((4,6,'192.0.2.1',50000,'203.0.113.8',443),42,1,0)
            with patch('bridge.LOG.debug') as debug,patch('bridge.LOG.warning') as warning:
                engine.connection(client,session)
            self.assertEqual(engine.count['canceled'],1);self.assertEqual(engine.count['errors'],0)
            warning.assert_not_called();debug.assert_called_once()
            self.assertEqual(engine.status.recent[0]['phase'],'client_hello')

    def test_reset_during_connect_is_still_an_error(self):
        import bridge
        from core import Hello
        from unittest.mock import Mock
        with tempfile.TemporaryDirectory() as temp:
            engine=self.make_bridge(Path(temp));engine.read_hello=Mock(return_value=(b'hello',Hello('example.com')))
            upstream=Mock();upstream.connect.side_effect=ConnectionResetError('server refused')
            session=bridge.Session((4,6,'192.0.2.1',50000,'203.0.113.8',443),42,1,0)
            with patch('bridge.socket.socket',return_value=upstream),patch('bridge.LOG.warning') as warning:
                engine.connection(Mock(),session)
            self.assertEqual(engine.count['errors'],1);warning.assert_called_once()
            self.assertEqual(engine.status.recent[0]['result'],'error')

    def test_reset_after_connect_has_separate_counter(self):
        import bridge
        from core import Hello
        from unittest.mock import Mock
        with tempfile.TemporaryDirectory() as temp:
            engine=self.make_bridge(Path(temp));engine.read_hello=Mock(return_value=(b'hello',Hello('example.com')))
            session=bridge.Session((4,6,'192.0.2.1',50000,'203.0.113.8',443),42,1,0)
            with patch('bridge.socket.socket',return_value=Mock()),patch('bridge.relay',side_effect=ConnectionResetError('closed')),patch('bridge.LOG.debug') as debug:
                engine.connection(Mock(),session)
            self.assertEqual(engine.count['resets'],1);self.assertEqual(engine.count['errors'],0)
            self.assertEqual(engine.status.recent[0]['result'],'reset');debug.assert_called_once()
