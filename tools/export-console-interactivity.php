<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$suites=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR);
foreach (['console-application','console-command','console-output-style'] as $suite) foreach ($suites[$suite]['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned prompt source changed: '.$file);
if (hash_file('sha256',$argv[1].'/Application.php')!==$suites['console-application']['runtimeFiles']['laravel/framework/src/Illuminate/Console/Application.php']) throw new RuntimeException('Application source changed.');
class InteractiveTrace { public $interactive; public $prompts=0; public $answer; public $levels=[]; public $inputSame; }
class InteractiveProbe extends Illuminate\Console\Command implements Illuminate\Contracts\Console\PromptsForMissingInput {
    public function __construct(private InteractiveTrace $trace,private string $mode,private ?string $fallback,string $name='interactive') { $this->signature=$name.' {name'.($mode==='missing' ? '' : '?').'}'; parent::__construct(); }
    protected function initialize(Symfony\Component\Console\Input\InputInterface $input,Symfony\Component\Console\Output\OutputInterface $output): void { $this->trace->interactive=$input->isInteractive(); $this->trace->levels=array_map(fn($level)=>$level->isInteractive(),$this->getApplication()->getCommandChain()->getInputs()); }
    protected function promptForMissingArgumentsUsing() { return ['name'=>function() { $this->trace->prompts++; return 'foo'; }]; }
    public function handle() {
        $this->trace->inputSame=$this->getApplication()->getCommandChain()->getInput(self::class)===$this->input;
        $this->trace->answer=match($this->mode) {
            'missing'=>$this->argument('name'), 'ask'=>$this->ask('Question',$this->fallback),
            'choice'=>$this->choice('Choose',['yes','no'],$this->fallback,1),
            'multiple'=>$this->choice('Choose',['yes','no'],$this->fallback,1,true),
        }; return 7;
    }
}
$requests=[];
foreach (['',' -n',' --no-interaction',' --no-interaction=false',' -q',' --silent',' -vn',' -nv',' -- -n'] as $flags) $requests[]=['kind'=>'line','input'=>'interactive'.$flags];
foreach ([[],['--no-interaction'=>false],['--no-interaction'=>true],['--no-interaction'=>null],['-n'=>false],['--quiet'=>false],['--silent'=>false],['--no-interaction'=>true,'name'=>'given'],['name'=>'given']] as $input) $requests[]=['kind'=>'values','input'=>$input];
$cases=[];
foreach ([['missing',null],['ask',null],['ask',' default '],['choice',null],['choice','0'],['choice','bad'],['multiple',null],['multiple','0,1']] as [$mode,$fallback]) foreach ([-1,0,1] as $shell) foreach ([16,32] as $initial) foreach ($requests as $request) {
    $_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']=(string)$shell; putenv('SHELL_VERBOSITY='.$shell);
    $trace=new InteractiveTrace; $container=new Illuminate\Foundation\Application; $container['env']='testing';
    $app=new Illuminate\Console\Application($container,new Illuminate\Events\Dispatcher($container),'testing'); $app->add(new InteractiveProbe($trace,$mode,$fallback));
    $stream=fopen('php://memory','r+'); fwrite($stream,"0\nunused\n"); rewind($stream);
    $input=$request['kind']==='line' ? new Symfony\Component\Console\Input\StringInput($request['input']) : new Symfony\Component\Console\Input\ArrayInput(['command'=>'interactive',...$request['input']]); $input->setStream($stream);
    $buffer=new Symfony\Component\Console\Output\BufferedOutput($initial); $status=null; $error=null;
    try { $status=$app->run($input,$buffer); } catch (Throwable $e) { $error=$e->getMessage(); }
    $remaining=stream_get_contents($stream); fclose($stream);
    $cases[]=$request+compact('mode','fallback','shell','initial','status','error','remaining')+['interactive'=>$trace->interactive,'prompts'=>$trace->prompts,'answer'=>$trace->answer,'inputSame'=>$trace->inputSame,'outputEmpty'=>$buffer->fetch()===''];
}
class InteractiveParent extends Illuminate\Console\Command {
    protected $signature='parent {--silent-child}';
    public function handle() {
        $this->laravel['interactive-trace']->levels[]=$this->input->isInteractive();
        return $this->option('silent-child') ? $this->callSilent(InteractiveChild::class) : $this->call(InteractiveChild::class);
    }
}
class InteractiveChild extends Illuminate\Console\Command implements Illuminate\Contracts\Console\PromptsForMissingInput {
    protected $signature='child {name}';
    protected function initialize(Symfony\Component\Console\Input\InputInterface $input,Symfony\Component\Console\Output\OutputInterface $output): void { $this->laravel['interactive-trace']->levels[]=$input->isInteractive(); }
    protected function promptForMissingArgumentsUsing() { return ['name'=>function() { $this->laravel['interactive-trace']->prompts++; return 'foo'; }]; }
    public function handle() { return 9; }
}
$nested=[];
foreach ([[],['--no-interaction'=>false],['--no-interaction'=>true],['--quiet'=>false],['--quiet'=>true],['--silent'=>true]] as $parameters) foreach ([false,true] as $silent) {
    $_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']='0'; putenv('SHELL_VERBOSITY=0');
    $trace=new InteractiveTrace; $container=new Illuminate\Foundation\Application; $container['env']='testing'; $container->instance('interactive-trace',$trace);
    $app=new Illuminate\Console\Application($container,new Illuminate\Events\Dispatcher($container),'testing'); $app->add(new InteractiveParent);
    if ($silent) $parameters['--silent-child']=true;
    $status=null; $error=null; try { $status=$app->call('parent',$parameters); } catch (Throwable $e) { $error=$e->getMessage(); }
    $nested[]=compact('parameters','status','error')+['levels'=>$trace->levels,'prompts'=>$trace->prompts];
}
$requests=[];
foreach (['tree interactive','tree -n interactive','tree -q interactive','tree --no-interaction=false interactive','tree interactive -n'] as $input) $requests[]=['kind'=>'line','input'=>$input];
foreach ([[],['--no-interaction'=>false],['--no-interaction'=>true]] as $parameters) $requests[]=['kind'=>'values','input'=>[0=>'interactive',...$parameters]];
$trees=[];
foreach ([-1,0] as $shell) foreach ($requests as $request) {
    $_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']=(string)$shell; putenv('SHELL_VERBOSITY='.$shell);
    $trace=new InteractiveTrace; $container=new Illuminate\Foundation\Application; $container['env']='testing';
    $app=new Illuminate\Console\Application($container,new Illuminate\Events\Dispatcher($container),'testing'); $app->add(new Symfony\Component\Console\Command\Command('tree')); $app->add(new InteractiveProbe($trace,'missing',null,'tree:interactive'));
    $status=null; $error=null; try { $status=$request['kind']==='line' ? $app->call($request['input']) : $app->call('tree',$request['input']); } catch (Throwable $e) { $error=$e->getMessage(); }
    $trees[]=$request+compact('shell','status','error')+['interactive'=>$trace->interactive,'levels'=>$trace->levels,'prompts'=>$trace->prompts,'inputSame'=>$trace->inputSame];
}
file_put_contents($argv[2],json_encode(['reference'=>'Actual pinned Laravel missing-input closures, ask/choice helpers, raw application configureIO, nested class calls and runtime trees. Stream consumption and initialization interactivity are observed independently of terminal decoration.','cases'=>$cases,'nested'=>$nested,'trees'=>$trees],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
