<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-manual-failure'];
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned failure runtime changed: '.$file);
if(hash_file('sha256',$argv[1].'/CommandManualFailTest.php')!==$spec['files']['tests/Integration/Console/CommandManualFailTest.php']) throw new RuntimeException('Original manual failure tests changed.');
class SpecificManualFailure extends Illuminate\Console\ManuallyFailedException {}
class FailureCommand extends Illuminate\Console\Command {
    protected $signature='app:fail'; public array $trace=[]; public $original;
    public function __construct(public string $kind,public string $message) {parent::__construct(); $this->original=match($kind) {'runtime'=>new RuntimeException($message),'manual'=>new Illuminate\Console\ManuallyFailedException($message),'subclass'=>new SpecificManualFailure($message),default=>null};}
    protected function initialize(Symfony\Component\Console\Input\InputInterface $input,Symfony\Component\Console\Output\OutputInterface $output): void {if($this->kind==='initialize') {$this->trace[]='initialize'; $this->fail($this->message);}}
    public function handle() {$this->trace[]='handle'; $this->trigger(); $this->trace[]='after'; return 0;}
    protected function trigger() {$this->trace[]='trigger'; match($this->kind) {'default'=>$this->fail(),'null'=>$this->fail(null),'runtime','manual','subclass'=>$this->fail($this->original),default=>$this->fail($this->message)};}
}
class IsolatedFailureCommand extends FailureCommand implements Illuminate\Contracts\Console\Isolatable {}
$file=fopen($argv[2],'wb'); fwrite($file,"{\"cases\":[\n"); $first=true;
$originalContainer=Illuminate\Container\Container::getInstance();
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR'); putenv('KONSOLE_VERSION'); putenv('IDEA_INITIAL_DIRECTORY');
try {
foreach(['default','null','message','manual','runtime','subclass','initialize','async'] as $kind) foreach(in_array($kind,['default','null'],true)?['unused']:['Whoops!','','[item] failed.','Read /app/file.php.',"日本\nline"] as $message) foreach([8,16,32,64,128,256] as $verbosity) foreach([false,true] as $decorated) foreach([false,true] as $isolated) {
    $container=new Illuminate\Foundation\Application('/app'); Illuminate\Container\Container::setInstance($container);
    $mutex=new class implements Illuminate\Console\CommandMutex {public array $calls=[]; public function create($command) {$this->calls[]='create'; return true;} public function exists($command) {return false;} public function forget($command) {$this->calls[]='forget'; return true;}};
    $container->instance(Illuminate\Console\CommandMutex::class,$mutex);
    $command=$isolated?new IsolatedFailureCommand($kind,$message):new FailureCommand($kind,$message); $command->setLaravel($container);
    $input=new Symfony\Component\Console\Input\ArrayInput($isolated?['--isolated'=>true]:[]); $input->setInteractive(false); $output=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated);
    $exit=null; $error=null; $errorKind=null; $same=null;
    try {$exit=$command->run($input,$output);} catch(Throwable $failure) {$error=$failure->getMessage(); $errorKind=$failure instanceof Illuminate\Console\ManuallyFailedException?'manual':'runtime'; $same=$failure===$command->original;}
    $case=compact('kind','message','verbosity','decorated','isolated','exit','error','errorKind','same')+['output'=>$output->fetch(),'trace'=>$command->trace,'mutex'=>$mutex->calls,'newline'=>PHP_EOL];
    fwrite($file,($first?'':",\n").json_encode($case,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
}
fwrite($file,"\n],\"coercions\":[\n"); $first=true;
foreach(['',false,true,42,12.5] as $value) {
    $error=null; try {(new Illuminate\Console\Command)->fail($value);} catch(Throwable $failure) {$error=$failure->getMessage();}
    fwrite($file,($first?'':",\n").json_encode(compact('value','error'),JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
}
fwrite($file,"\n]}\n");
} finally {fclose($file); Illuminate\Container\Container::setInstance($originalContainer);}
