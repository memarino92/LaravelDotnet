<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-application'];
foreach ($spec['runtimeFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned console source changed: '.$file);
if (hash_file('sha256',$argv[1].'/Application.php')!==hash_file('sha256',__DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Console/Application.php')) throw new \RuntimeException('Downloaded application differs from the runtime.');
$_SERVER['PHP_SELF']='dispatch-app'; $_SERVER['argv'][0]='dispatch-app'; $_SERVER['SHELL']='';
$_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']='0'; putenv('SHELL_VERBOSITY=0');
class DispatchTrace { public $runs=0; public $constructed=0; public $arguments=null; public $options=null; }
class DispatchCommand extends \Illuminate\Console\Command {
    protected $signature='dispatch {name?} {--flag} {--value=}';
    protected $aliases=['dispatch-alias'];
    protected $description='Run a tracked command';
    protected $help='Tracks execution of %command.name%.';
    public function __construct(private DispatchTrace $trace) { parent::__construct(); }
    public function handle() {
        $this->trace->runs++; $this->trace->arguments=$this->arguments(); $this->trace->options=$this->options();
        $this->line('handled:'.($this->argument('name') ?? '(null)')); return 9;
    }
}
#[\Symfony\Component\Console\Attribute\AsCommand(name: 'broken')]
class BrokenDispatchCommand extends \Illuminate\Console\Command {
    public function __construct(DispatchTrace $trace) { $trace->constructed++; throw new \RuntimeException('broken constructor'); }
}
#[\Symfony\Component\Console\Attribute\AsCommand(name: 'lazy')]
class LazyDispatchCommand extends \Illuminate\Console\Command {
    public function __construct(private DispatchTrace $trace) { $trace->constructed++; parent::__construct(); }
    public function handle() { $this->trace->runs++; $this->trace->arguments=$this->arguments(); $this->trace->options=$this->options(); return 0; }
}
$requests=[];
foreach ([
    'dispatch', 'dispatch-alias target', 'dispatch --version', 'dispatch-alias --version', '-V dispatch',
    'dispatch --version --help', 'dispatch --help --version', 'dispatch --version=bad', 'dispatch -Vextra',
    'dispatch target extra --unknown --version', 'dispatch --version --quiet', 'dispatch --version --silent',
    'dispatch --help', 'dispatch-alias --help', '-h dispatch', 'dispatch target --help',
    'dispatch --help --format=json', 'dispatch --help --format=bad', 'dispatch --help=false', 'dispatch -hello',
    'dispatch -qh', 'dispatch -hq', 'dispatch --help --quiet', 'dispatch --help --silent',
    'dispatch -- --help', 'dispatch -- --version', 'dispatch --help -- --format=json',
    'broken --version', 'broken --help', 'broken', 'missing --version',
    'dispatch --version -- --quiet', 'dispatch --quiet -- --version', 'dispatch --help -- --version',
    'lazy --version', 'lazy --help', 'lazy'
] as $line) $requests[]=['line',$line];
foreach ([
    ['--version'=>true], ['--version'=>false], ['--version'=>null], ['--version'=>'0'], ['--version'=>'bad'],
    ['--version'=>true,'--help'=>true], ['--version'=>false,'--quiet'=>false],
    ['--help'=>true], ['--help'=>false], ['--help'=>null], ['--help'=>'0'], ['--help'=>true,'--quiet'=>false],
    ['--help'=>true,'--format'=>'json'], ['--help'=>true,'--format'=>'bad'],
    ['--help'=>true,'name'=>'target'], [0=>'--version'], [0=>'--help'], [0=>true],
    ['--'=>true,'--version'=>true], [0=>'--','--version'=>true], ['--version=bad'=>true]
] as $values) $requests[]=['values',$values];
$executions=[];
foreach ($requests as [$kind,$request]) {
    $trace=new DispatchTrace; $container=new \Illuminate\Foundation\Application; $container['env']='testing'; $container->instance(DispatchTrace::class,$trace);
    $application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
    $application->add(new DispatchCommand($trace)); $application->resolve(BrokenDispatchCommand::class); $application->resolve(LazyDispatchCommand::class); $application->setContainerCommandLoader();
    $status=null; $error=null;
    try { $status=$kind==='line' ? $application->call($request) : $application->call('dispatch',$request); }
    catch (\Throwable $failure) { $cause=$failure; while ($cause->getPrevious()) $cause=$cause->getPrevious(); $error=['type'=>class_basename($failure),'message'=>$failure->getMessage(),'cause'=>$cause->getMessage()]; }
    $executions[]=['kind'=>$kind,'input'=>$request,'status'=>$status,'error'=>$error,'output'=>str_replace("\r\n","\n",$application->output()),'runs'=>$trace->runs,'constructed'=>$trace->constructed,'arguments'=>$trace->arguments,'options'=>$trace->options];
}
$lookups=[];
foreach ([[['has','lazy'],['has','lazy'],['get','lazy']],[['has','missing']],[['has','broken'],['has','broken']]] as $operations) {
    $trace=new DispatchTrace; $container=new \Illuminate\Foundation\Application; $container['env']='testing'; $container->instance(DispatchTrace::class,$trace);
    $application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
    $application->resolve(LazyDispatchCommand::class); $application->resolve(BrokenDispatchCommand::class); $application->setContainerCommandLoader();
    $results=[];
    foreach ($operations as [$method,$name]) {
        $value=null; $error=null;
        try { $value=$method==='has' ? $application->has($name) : $application->get($name)->getName(); }
        catch (\Throwable $failure) { $cause=$failure; while ($cause->getPrevious()) $cause=$cause->getPrevious(); $error=['type'=>class_basename($failure),'cause'=>$cause->getMessage()]; }
        $results[]=['method'=>$method,'name'=>$name,'value'=>$value,'error'=>$error,'constructed'=>$trace->constructed];
    }
    $lookups[]=$results;
}
$versions=[];
foreach (['UNKNOWN','','<comment>dev</comment>','café/日本語'] as $version) {
    $trace=new DispatchTrace; $container=new \Illuminate\Foundation\Application; $container['env']='testing';
    $application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),$version); $application->add(new DispatchCommand($trace));
    $status=$application->call('dispatch --version');
    $versions[]=['version'=>$version,'status'=>$status,'output'=>str_replace("\r\n","\n",$application->output()),'runs'=>$trace->runs];
}
file_put_contents($argv[2],json_encode(['reference'=>'Actual pinned Laravel Application::call through Symfony Application::run/doRun. Help/version detection, aliases, separators, option ordering and lazy constructor failures are observed with fresh application/container instances.','executions'=>$executions,'lookups'=>$lookups,'versions'=>$versions],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
