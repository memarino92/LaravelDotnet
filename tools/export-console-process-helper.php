<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-process-helper'];
if(hash_file('sha256',$argv[1].'/ProcessHelperTest.php')!==$spec['files']['Tests/Helper/ProcessHelperTest.php']) throw new RuntimeException('Original process helper tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned process runtime changed: '.$path);
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
class FixtureConsoleProcess extends Symfony\Component\Process\Process {
    public function __construct(public array $chunks,public int $code){parent::__construct(['reference']);}
    public function getCommandLine():string{return 'command <arg> C:\\';}
    public function run(?callable $callback=null,array $env=[]):int{foreach($this->chunks as [$type,$text])if($callback)$callback($type,$text);return $this->code;}
    public function isSuccessful():bool{return $this->code===0;}
    public function getExitCode():?int{return $this->code;}
}
$cases=[];
foreach([false,true] as $channel) foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach([32,128,256] as $threshold) foreach([0,252] as $exit) foreach([null,'An <error> occurred C:\\'] as $error) {
    $stdout=fopen('php://memory','w+');$stderr=fopen('php://memory','w+');$buffer=$channel?new Symfony\Component\Console\Output\ConsoleOutput($verbosity,$decorated):new Symfony\Component\Console\Output\StreamOutput($stdout,$verbosity,$decorated);
    if($channel){$property=new ReflectionProperty(Symfony\Component\Console\Output\StreamOutput::class,'stream');$property->setValue($buffer,$stdout);$property->setValue($buffer->getErrorOutput(),$stderr);}
    $chunks=[['out','<info>42</info>'],['err',"failure\nnext"],['out',"tail\\"]];$process=new FixtureConsoleProcess($chunks,$exit);$helper=new Symfony\Component\Console\Helper\ProcessHelper();$helper->setHelperSet(new Symfony\Component\Console\Helper\HelperSet([new Symfony\Component\Console\Helper\DebugFormatterHelper()]));$seen=[];
    $result=$helper->run($buffer,$process,$error,static function($type,$text)use(&$seen){$seen[]=[$type,$text];},$threshold);rewind($stdout);rewind($stderr);
    $cases[]=['newline'=>PHP_EOL,'channel'=>$channel,'decorated'=>$decorated,'verbosity'=>$verbosity,'threshold'=>$threshold,'exit'=>$exit,'error'=>$error,'command'=>$process->getCommandLine(),'chunks'=>$chunks,'seen'=>$seen,'out'=>stream_get_contents($stdout),'err'=>stream_get_contents($stderr),'same'=>$result===$process];fclose($stdout);fclose($stderr);
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
