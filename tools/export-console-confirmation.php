<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$suites=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR);
foreach (['console-command','console-application','console-output-style'] as $suite) foreach ($suites[$suite]['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned confirmation source changed: '.$file);
if (hash_file('sha256',$argv[1].'/InteractsWithIO.php')!==$suites['console-command']['runtimeFiles']['laravel/framework/src/Illuminate/Console/Concerns/InteractsWithIO.php']) throw new RuntimeException('Downloaded IO trait changed.');
class ConfirmationProbe extends Illuminate\Console\Command {
    public $answers=[];
    public function __construct(private array $defaults) { parent::__construct(); }
    public function handle() { foreach ($this->defaults as $default) $this->answers[]=$this->confirm('Confirm',$default); }
}
$cases=[];
$feeds=["","\n","yes\n","YES\n","y\n","Y\n","yep\n","yellow\n","no\n","n\n","N\n","false\n","true\n","1\n","0\n","foo\n","  yes  \n","\tY\t\n"," \n","ÿyes\n","Ｙ\n","y\0suffix\n","YeS\nremaining\n"];
foreach ([false,true] as $fallback) foreach ([false,true] as $interactive) foreach ($feeds as $feed) {
    $command=new ConfirmationProbe([$fallback]); $command->setLaravel(new Illuminate\Foundation\Application(__DIR__));
    $input=new Symfony\Component\Console\Input\ArrayInput([]); $input->setInteractive($interactive);
    $stream=fopen('php://memory','r+'); fwrite($stream,$feed); rewind($stream); $input->setStream($stream);
    $buffer=new Symfony\Component\Console\Output\BufferedOutput; $command->run($input,$buffer);
    $remaining=stream_get_contents($stream); fclose($stream);
    $cases[]=compact('fallback','interactive','feed','remaining')+['result'=>$command->answers[0],'finalInteractive'=>$input->isInteractive(),'outputEmpty'=>$buffer->fetch()===''];
}
$sequences=[];
foreach (["","bad\n","y\nn\nremaining\n","\n\n"] as $feed) {
    $command=new ConfirmationProbe([false,true]); $command->setLaravel(new Illuminate\Foundation\Application(__DIR__));
    $input=new Symfony\Component\Console\Input\ArrayInput([]); $stream=fopen('php://memory','r+'); fwrite($stream,$feed); rewind($stream); $input->setStream($stream);
    $command->run($input,new Symfony\Component\Console\Output\BufferedOutput);
    $remaining=stream_get_contents($stream); fclose($stream);
    $sequences[]=compact('feed','remaining')+['results'=>$command->answers,'finalInteractive'=>$input->isInteractive()];
}
file_put_contents($argv[2],json_encode(['reference'=>'Actual pinned Laravel Command::confirm, Symfony ConfirmationQuestion normalization and EOF/input-state transitions with real streams.','cases'=>$cases,'sequences'=>$sequences],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
