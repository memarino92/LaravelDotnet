<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-cursor'];
if(hash_file('sha256',$argv[1].'/CursorTest.php')!==$spec['files']['Tests/CursorTest.php']) throw new RuntimeException('Original cursor tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned cursor runtime changed: '.$path);
use Symfony\Component\Console\Cursor;
use Symfony\Component\Console\Output\{StreamOutput,ConsoleOutput};
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
$cases=[];
foreach([false,true] as $channel) foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach([-2147483648,-1,0,1,6,12,2147483647] as $value) {
    $stdout=fopen('php://memory','w+');$stderr=fopen('php://memory','w+');$buffer=$channel?new ConsoleOutput($verbosity,$decorated):new StreamOutput($stdout,$verbosity,$decorated);
    if($channel){$property=new ReflectionProperty(StreamOutput::class,'stream');$property->setValue($buffer,$stdout);$property->setValue($buffer->getErrorOutput(),$stderr);}
    $cursor=new Cursor($buffer);$frames=[];
    $steps=[['moveUp'],['moveDown'],['moveRight'],['moveLeft'],['moveUp',$value],['moveDown',$value],['moveRight',$value],['moveLeft',$value],['moveToColumn',$value],['moveToPosition',$value,$value],['savePosition'],['hide'],['clearLine'],['clearLineAfter'],['clearOutput'],['clearScreen'],['restorePosition'],['show']];
    foreach($steps as $step){$method=array_shift($step);$returned=$cursor->{$method}(...$step);rewind($stdout);rewind($stderr);$frames[]=['method'=>$method,'arguments'=>$step,'same'=>$cursor===$returned,'out'=>stream_get_contents($stdout),'err'=>stream_get_contents($stderr)];ftruncate($stdout,0);rewind($stdout);ftruncate($stderr,0);rewind($stderr);}
    $cases[]=['channel'=>$channel,'decorated'=>$decorated,'verbosity'=>$verbosity,'frames'=>$frames];fclose($stdout);fclose($stderr);
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
