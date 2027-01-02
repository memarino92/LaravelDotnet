<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-application'];
foreach ($spec['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned source changed: '.$file);
foreach (['console-command','console-output-style'] as $suite) foreach (json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)[$suite]['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned command/output source changed: '.$file);
if (hash_file('sha256',$argv[1].'/Application.php')!==hash_file('sha256',__DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Console/Application.php')) throw new RuntimeException('Application source changed.');
class VerbosityProbe extends Symfony\Component\Console\Command\Command {
    public $level;
    protected function configure(): void { $this->setName('io')->addArgument('rest',Symfony\Component\Console\Input\InputArgument::IS_ARRAY); }
    protected function execute(Symfony\Component\Console\Input\InputInterface $input,Symfony\Component\Console\Output\OutputInterface $output): int {
        $this->level=$output->getVerbosity();
        foreach ([16,32,64,128,256] as $minimum) $output->writeln('level:'.$minimum,$minimum);
        return 7;
    }
}
$requests=[];
foreach (['io','io -v','io -vv','io -vvv','io -vvvv','io --verbose','io --verbose=1','io --verbose=2','io --verbose=3','io --verbose=0','io --verbose 2','io -q','io --quiet','io --silent','io --quiet -vvv','io --silent -q','io -vq','io -qv','io -- -vvv','io --quiet=false','io --silent=false','io --version','io --version -q'] as $input) $requests[]=['kind'=>'line','input'=>$input];
foreach ([[],['--verbose'=>true],['--verbose'=>false],['--verbose'=>null],['--verbose'=>1],['--verbose'=>2],['--verbose'=>3],['--verbose'=>'2'],['--verbose'=>0],['-vv'=>true],['-vvv'=>true],['--quiet'=>false],['--silent'=>null],['--verbose'=>3,'--quiet'=>false],['0'=>'--','1'=>'-vvv']] as $input) $requests[]=['kind'=>'values','input'=>$input];
$cases=[];
foreach ([-3,-2,-1,0,1,2,3,4] as $shell) foreach ([32,256] as $initial) foreach ($requests as $request) {
    $_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']=(string)$shell; putenv('SHELL_VERBOSITY='.$shell);
    $container=new Illuminate\Container\Container; $app=new Illuminate\Console\Application($container,new Illuminate\Events\Dispatcher($container),'testing');
    $probe=new VerbosityProbe; $app->add($probe); $buffer=new Symfony\Component\Console\Output\BufferedOutput($initial); $status=null; $error=null;
    try { $status=$request['kind']==='line' ? $app->call($request['input'],[],$buffer) : $app->call('io',$request['input'],$buffer); }
    catch (Throwable $e) { $error=$e->getMessage(); }
    $cases[]=$request+compact('shell','initial','status','error')+['level'=>$probe->level,'output'=>$buffer->fetch(),'finalLevel'=>$buffer->getVerbosity()];
}
class VerbosityParent extends Illuminate\Console\Command {
    protected $signature='parent {--child-quiet} {--child-silent} {--mutate}';
    public function handle() {
        $trace=$this->laravel['verbosity-trace']; $trace->levels[]=$this->output->getVerbosity();
        $arguments=[]; if ($this->option('child-quiet')) $arguments['--quiet']=true; if ($this->option('mutate')) $arguments['--mutate']=true;
        $status=$this->option('child-silent') ? $this->callSilent(VerbosityChild::class,$arguments) : $this->call(VerbosityChild::class,$arguments);
        $trace->levels[]=$this->output->getVerbosity(); $this->line('parent',null,16); return $status;
    }
}
class VerbosityChild extends Illuminate\Console\Command {
    protected $signature='child {--mutate}';
    public function handle() {
        $trace=$this->laravel['verbosity-trace']; $trace->levels[]=$this->output->getVerbosity();
        if ($this->option('mutate')) $this->output->setVerbosity(256);
        $trace->levels[]=$this->output->getVerbosity(); foreach ([16,32,64,128,256] as $minimum) $this->line('child:'.$minimum,null,$minimum); return 9;
    }
}
$nested=[];
foreach (['',' -q',' -vvv',' --silent'] as $flags) foreach (['',' --child-quiet',' --child-silent',' --mutate',' --child-silent --mutate'] as $child) {
    $_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']='0'; putenv('SHELL_VERBOSITY=0');
    $container=new Illuminate\Foundation\Application; $container['env']='testing'; $trace=(object)['levels'=>[]]; $container->instance('verbosity-trace',$trace);
    $app=new Illuminate\Console\Application($container,new Illuminate\Events\Dispatcher($container),'testing'); $app->add(new VerbosityParent);
    $input='parent'.$flags.$child; $status=$app->call($input); $nested[]=compact('input','status')+['levels'=>$trace->levels,'output'=>$app->output()];
}
file_put_contents($argv[2],json_encode(['reference'=>'Actual pinned Laravel application calls with Symfony output thresholds and raw argv/ArrayInput verbosity detection.','cases'=>$cases,'nested'=>$nested],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
